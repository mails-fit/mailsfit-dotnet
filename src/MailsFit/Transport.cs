using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace MailsFit;

/// <summary>HTTP plumbing shared by every resource: auth, retries, error mapping, JSON and polling.</summary>
internal sealed class Transport
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly TimeSpan BaseBackoff = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(8);

    /// <summary>A longer Retry-After is surfaced as <see cref="RateLimitException"/> instead of blocking the caller.</summary>
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(60);

#pragma warning disable CA5394 // Jitter for retry backoff, not security.
    private static readonly ThreadLocal<Random> Jitter = new(() => new Random(Guid.NewGuid().GetHashCode()));
#pragma warning restore CA5394

    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly string? _apiKey;
    private readonly TimeSpan _timeout;
    private readonly int _maxRetries;

    internal Transport(HttpClient http, string baseUrl, string? apiKey, TimeSpan timeout, int maxRetries, TimeSpan pollInterval)
    {
        _http = http;
        _baseUrl = baseUrl;
        _apiKey = apiKey;
        _timeout = timeout;
        _maxRetries = maxRetries;
        PollInterval = pollInterval;
    }

    internal TimeSpan PollInterval { get; }

    /// <summary>Sends a request and decodes the JSON response; throws when the body is empty.</summary>
    internal async Task<T> SendJsonAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct,
        IReadOnlyDictionary<string, string?>? query = null, IReadOnlyDictionary<string, string>? headers = null)
    {
        Func<HttpContent>? content = body == null ? null : () => JsonBody(body);
        using var res = await SendAsync(method, path, content, query, headers, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        var bytes = await res.Content.ReadBytesAsync(ct).ConfigureAwait(false);
        if (bytes.Length == 0)
        {
            throw new MailsFitException("mails.fit answered with an empty body");
        }
        try
        {
            return JsonSerializer.Deserialize<T>(bytes, Json) ?? throw new MailsFitException("mails.fit answered with an empty body");
        }
        catch (JsonException e)
        {
            throw new MailsFitException("Could not decode the API response", e);
        }
    }

    /// <summary>Sends a request whose answer has no body (204).</summary>
    internal async Task SendNoContentAsync(HttpMethod method, string path, CancellationToken ct)
    {
        using var res = await SendAsync(method, path, null, null, null, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
    }

    internal static HttpContent JsonBody(object body) =>
        new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");

    /// <summary>
    /// Sends with retries: 429/503 for any method (honouring Retry-After), connection failures and
    /// timeouts for GET. Returns only successful responses; the caller disposes them.
    /// </summary>
    internal async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, Func<HttpContent>? content,
        IReadOnlyDictionary<string, string?>? query, IReadOnlyDictionary<string, string>? headers,
        HttpCompletionOption completion, CancellationToken ct)
    {
        var url = BuildUrl(path, query);
        for (var attempt = 0; ; attempt++)
        {
            HttpResponseMessage res;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(_timeout);
                using var req = new HttpRequestMessage(method, url);
                req.Headers.TryAddWithoutValidation("User-Agent", "mailsfit-dotnet/" + MailsFitClient.Version);
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                if (_apiKey != null)
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
                }
                if (headers != null)
                {
                    foreach (var h in headers)
                    {
                        req.Headers.TryAddWithoutValidation(h.Key, h.Value);
                    }
                }
                req.Content = content?.Invoke();
                try
                {
                    res = await _http.SendAsync(req, completion, timeout.Token).ConfigureAwait(false);
                }
                catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !ct.IsCancellationRequested))
                {
                    if (method == HttpMethod.Get && attempt < _maxRetries)
                    {
                        await Task.Delay(Backoff(attempt), ct).ConfigureAwait(false);
                        continue;
                    }
                    throw e is OperationCanceledException
                        ? new MailsFitTimeoutException($"Request to mails.fit timed out after {_timeout.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s", e)
                        : new MailsFitException("Request to mails.fit failed: " + e.Message, e);
                }
            }

            if (res.IsSuccessStatusCode)
            {
                return res;
            }

            ApiException error;
            using (res)
            {
                var body = await res.Content.ReadTextAsync(ct).ConfigureAwait(false);
                var retryAfter = RetryAfter(res, body);
                var status = (int)res.StatusCode;
                if ((status == 429 || status == 503) && attempt < _maxRetries && (retryAfter == null || retryAfter <= MaxRetryAfter))
                {
                    await Task.Delay(retryAfter ?? Backoff(attempt), ct).ConfigureAwait(false);
                    continue;
                }
                error = ToException(status, body, res, retryAfter);
            }
            throw error;
        }
    }

    /// <summary>Polls <paramref name="fetch"/> every poll interval until <paramref name="done"/> holds or <paramref name="timeout"/> passes.</summary>
    internal async Task<T> PollAsync<T>(Func<CancellationToken, Task<T>> fetch, Func<T, bool> done, TimeSpan timeout, string what, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (true)
        {
            var value = await fetch(ct).ConfigureAwait(false);
            if (done(value))
            {
                return value;
            }
            if (DateTimeOffset.UtcNow + PollInterval > deadline)
            {
                throw new MailsFitTimeoutException("Timed out waiting for " + what);
            }
            await Task.Delay(PollInterval, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Idempotency-Key header for a charging call: the caller's key, or a random one. Every retry of
    /// that call sends the same headers, so the same key.
    /// </summary>
    internal static Dictionary<string, string> Idempotency(string? key) =>
        new() { ["Idempotency-Key"] = key ?? Guid.NewGuid().ToString() };

    internal static string Encode(string value) => Uri.EscapeDataString(value);

    private string BuildUrl(string path, IReadOnlyDictionary<string, string?>? query)
    {
        var url = new StringBuilder(_baseUrl).Append(path);
        if (query != null)
        {
            var sep = '?';
            foreach (var q in query.Where(q => q.Value != null))
            {
                url.Append(sep).Append(Encode(q.Key)).Append('=').Append(Encode(q.Value!));
                sep = '&';
            }
        }
        return url.ToString();
    }

    /// <summary>Exponential backoff with jitter: between half and all of 500 ms * 2^attempt, capped at 8 s.</summary>
    internal static TimeSpan Backoff(int attempt)
    {
        var cap = Math.Min(MaxBackoff.TotalMilliseconds, BaseBackoff.TotalMilliseconds * Math.Pow(2, Math.Min(attempt, 10)));
        return TimeSpan.FromMilliseconds((cap / 2) + (Jitter.Value!.NextDouble() * cap / 2));
    }

    /// <summary>Retry-After header in seconds or as an HTTP date; tools endpoints also send <c>retry_after</c> in the body.</summary>
    private static TimeSpan? RetryAfter(HttpResponseMessage res, string body)
    {
        var header = res.Headers.RetryAfter;
        if (header?.Delta is { } delta)
        {
            return delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
        }
        if (header?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
        }
        var doc = Parse(body);
        if (doc is { } root && root.ValueKind == JsonValueKind.Object && root.TryGetProperty("retry_after", out var ra) && ra.TryGetInt64(out var secs))
        {
            return TimeSpan.FromSeconds(Math.Max(0, secs));
        }
        return null;
    }

    private static JsonElement? Parse(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Maps <c>{"error":{"code","message"}}</c> or <c>{"error":"message"}</c> to a typed exception.</summary>
    private static ApiException ToException(int status, string body, HttpResponseMessage res, TimeSpan? retryAfter)
    {
        string? code = null;
        string? message = null;
        if (Parse(body) is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("error", out var error))
        {
            if (error.ValueKind == JsonValueKind.Object)
            {
                code = error.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
                message = error.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            }
            else if (error.ValueKind == JsonValueKind.String)
            {
                message = error.GetString();
            }
        }
        message ??= "mails.fit answered HTTP " + status.ToString(CultureInfo.InvariantCulture);
        var requestId = res.Headers.TryGetValues("X-Request-Id", out var ids) ? ids.FirstOrDefault() : null;
        return status switch
        {
            400 or 422 => new ValidationException(status, code, message, requestId),
            401 => new AuthenticationException(status, code, message, requestId),
            402 => new InsufficientCreditsException(status, code, message, requestId),
            403 => new PermissionException(status, code, message, requestId),
            404 => new NotFoundException(status, code, message, requestId),
            429 => new RateLimitException(status, code, message, requestId, retryAfter),
            _ => new ApiException(status, code, message, requestId),
        };
    }
}
