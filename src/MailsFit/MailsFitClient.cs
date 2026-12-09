using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MailsFit;

/// <summary>
/// Client for the mails.fit API. Thread-safe; create one and share it, or register it as a typed
/// client with <c>services.AddHttpClient&lt;MailsFitClient&gt;()</c>.
/// </summary>
/// <example>
/// <code>
/// var client = new MailsFitClient(); // key from MAILSFIT_API_KEY
/// var result = await client.VerifyAsync("jane@example.com");
/// </code>
/// </example>
public sealed class MailsFitClient : IDisposable
{
    /// <summary>SDK version sent in the User-Agent header.</summary>
    public const string Version = "0.1.0";

    /// <summary>Production API address.</summary>
    public const string DefaultBaseUrl = "https://api.mails.fit";

    private static readonly TimeSpan DefaultVerifyTimeout = TimeSpan.FromMinutes(5);

    private readonly Transport _transport;
    private readonly HttpClient? _ownedHttp;

    /// <summary>Creates a client with default settings.</summary>
    /// <param name="apiKey">API key; defaults to the <c>MAILSFIT_API_KEY</c> environment variable.</param>
    public MailsFitClient(string? apiKey = null) : this(new MailsFitClientOptions { ApiKey = apiKey })
    {
    }

    /// <summary>Creates a client that owns its <see cref="HttpClient"/>.</summary>
    public MailsFitClient(MailsFitClientOptions options) : this(null, options)
    {
    }

    /// <summary>
    /// Creates a client on an existing <see cref="HttpClient"/> (for example one from
    /// <c>IHttpClientFactory</c>). The client is not disposed by <see cref="Dispose"/>; its
    /// <c>BaseAddress</c> and <c>Timeout</c> are not used.
    /// </summary>
    public MailsFitClient(HttpClient? httpClient, MailsFitClientOptions? options = null)
    {
        options ??= new MailsFitClientOptions();
        var key = options.ApiKey ?? Environment.GetEnvironmentVariable("MAILSFIT_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            key = null;
        }
        if (options.BaseUrl == null)
        {
            throw new ArgumentException("BaseUrl must be set", nameof(options));
        }
        var baseUrl = options.BaseUrl.TrimEnd('/');
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
            || !(uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && options.AllowInsecureHttp)))
        {
            throw new ArgumentException("BaseUrl must be an https URL (set AllowInsecureHttp for local testing)", nameof(options));
        }
        if (options.Timeout <= TimeSpan.Zero)
        {
            throw new ArgumentException("Timeout must be positive", nameof(options));
        }
        if (options.MaxRetries < 0)
        {
            throw new ArgumentException("MaxRetries must not be negative", nameof(options));
        }
        if (options.PollInterval < TimeSpan.Zero)
        {
            throw new ArgumentException("PollInterval must not be negative", nameof(options));
        }
        if (httpClient == null)
        {
            // Per-request timeouts are enforced by the transport, so the HttpClient's own is lifted.
            _ownedHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
        }
        _transport = new Transport(httpClient ?? _ownedHttp!, baseUrl, key, options.Timeout, options.MaxRetries, options.PollInterval);
        Lists = new Lists(_transport);
        Hooks = new Hooks(_transport);
        Monitors = new Monitors(_transport);
        PlacementTests = new PlacementTests(_transport);
        Tools = new Tools(_transport);
        FinderTasks = new FinderTasks(_transport);
    }

    /// <summary>List upload, progress, download and monitoring.</summary>
    public Lists Lists { get; }

    /// <summary>REST hook subscriptions (Zapier, Make and similar).</summary>
    public Hooks Hooks { get; }

    /// <summary>Blocklist monitors for IPs and domains.</summary>
    public Monitors Monitors { get; }

    /// <summary>Inbox placement tests.</summary>
    public PlacementTests PlacementTests { get; }

    /// <summary>Public DNS and deliverability tools, email finder and domain search.</summary>
    public Tools Tools { get; }

    /// <summary>Queued person lookups.</summary>
    public FinderTasks FinderTasks { get; }

    /// <summary>
    /// Verifies one address and waits for the result, polling while the check is pending.
    /// </summary>
    /// <exception cref="MailsFitTimeoutException">The result was not ready within <see cref="VerifyOptions.Timeout"/> (5 minutes by default).</exception>
    /// <exception cref="MailsFitException">The request failed.</exception>
    public async Task<Verification> VerifyAsync(string email, VerifyOptions? options = null, CancellationToken cancellationToken = default)
    {
        var timeout = options?.Timeout ?? DefaultVerifyTimeout;
        var v = await VerifyCallAsync(email, options?.WaitSeconds, options?.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        if (!v.IsPending || v.Id is not { } id)
        {
            return v;
        }
        return await _transport.PollAsync(ct => GetVerificationAsync(id, ct), r => !r.IsPending, timeout, "verification " + id, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Starts a verification and returns without polling: the result may be pending (poll it with
    /// <see cref="GetVerificationAsync"/>). The server does not wait unless <see cref="VerifyOptions.WaitSeconds"/> is set.
    /// </summary>
    public Task<Verification> VerifyNoWaitAsync(string email, VerifyOptions? options = null, CancellationToken cancellationToken = default) =>
        VerifyCallAsync(email, options?.WaitSeconds ?? 0, options?.IdempotencyKey, cancellationToken);

    private Task<Verification> VerifyCallAsync(string email, int? wait, string? idempotencyKey, CancellationToken ct)
    {
        if (email == null)
        {
            throw new ArgumentNullException(nameof(email));
        }
        CheckWait(wait);
        CheckIdempotencyKey(idempotencyKey, 200);
        return _transport.SendJsonAsync<Verification>(HttpMethod.Post, "/v1/verify", new VerifyBody(email, wait), ct, headers: Transport.Idempotency(idempotencyKey));
    }

    /// <summary>Verifies up to 100 addresses in one request. Pending items carry an id to poll with <see cref="GetVerificationAsync"/>.</summary>
    public Task<BatchVerification> VerifyBatchAsync(IEnumerable<string> emails, VerifyOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (emails == null)
        {
            throw new ArgumentNullException(nameof(emails));
        }
        var list = emails.ToList();
        if (list.Count is 0 or > 100)
        {
            throw new ArgumentException("VerifyBatchAsync takes 1 to 100 addresses", nameof(emails));
        }
        CheckWait(options?.WaitSeconds);
        CheckIdempotencyKey(options?.IdempotencyKey, 190);
        return _transport.SendJsonAsync<BatchVerification>(HttpMethod.Post, "/v1/verify/batch", new BatchBody(list, options?.WaitSeconds),
            cancellationToken, headers: Transport.Idempotency(options?.IdempotencyKey));
    }

    /// <summary>Fetches an earlier verification; it may still be pending.</summary>
    public Task<Verification> GetVerificationAsync(long id, CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<Verification>(HttpMethod.Get, "/v1/verify/" + id, null, cancellationToken);

    /// <summary>Returns the credit balance.</summary>
    public Task<Credits> GetCreditsAsync(CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<Credits>(HttpMethod.Get, "/v1/credits", null, cancellationToken);

    /// <summary>
    /// Enriches a domain from public data (1 credit, refunded when nothing was found); with
    /// <paramref name="email"/>, also checks its Gravatar presence. Company fields are untrusted text.
    /// </summary>
    public Task<Enrichment> EnrichAsync(string? domain, string? email = null, CancellationToken cancellationToken = default)
    {
        if (domain == null && email == null)
        {
            throw new ArgumentException("EnrichAsync needs a domain or an email");
        }
        return _transport.SendJsonAsync<Enrichment>(HttpMethod.Post, "/v1/enrich", new EnrichBody(domain, email), cancellationToken);
    }

    /// <summary>Disposes the HttpClient this instance created; an injected one is left alone.</summary>
    public void Dispose() => _ownedHttp?.Dispose();

    private static void CheckWait(int? wait)
    {
        if (wait is < 0 or > 25)
        {
            throw new ArgumentOutOfRangeException(nameof(wait), "WaitSeconds must be between 0 and 25");
        }
    }

    private static void CheckIdempotencyKey(string? key, int max)
    {
        if (key != null && (key.Length == 0 || key.Length > max))
        {
            throw new ArgumentException($"IdempotencyKey must have 1 to {max} characters", nameof(key));
        }
    }

    private sealed record VerifyBody(string Email, int? Wait);

    private sealed record BatchBody(IReadOnlyList<string> Emails, int? Wait);

    private sealed record EnrichBody(string? Domain, string? Email);
}
