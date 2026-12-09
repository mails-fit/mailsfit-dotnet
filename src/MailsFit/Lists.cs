using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MailsFit;

/// <summary>Bulk lists: upload, progress, CSV download and scheduled re-verification.</summary>
public sealed class Lists
{
    private static readonly TimeSpan DefaultWaitTimeout = TimeSpan.FromHours(1);
    private readonly Transport _transport;

    internal Lists(Transport transport) => _transport = transport;

    /// <summary>Creates a list from addresses (JSON body, at most 5 MB; upload a file for bigger lists).</summary>
    /// <param name="emails">Addresses to check.</param>
    /// <param name="name">List name.</param>
    /// <param name="webhookUrl">https URL notified with <c>list.completed</c>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public Task<EmailList> CreateAsync(IEnumerable<string> emails, string? name = null, string? webhookUrl = null, CancellationToken cancellationToken = default)
    {
        if (emails == null)
        {
            throw new ArgumentNullException(nameof(emails));
        }
        var list = emails.ToList();
        if (list.Count == 0)
        {
            throw new ArgumentException("A list needs at least one address", nameof(emails));
        }
        return _transport.SendJsonAsync<EmailList>(HttpMethod.Post, "/v1/lists", new CreateBody(list, name, webhookUrl), cancellationToken,
            headers: Transport.Idempotency(null));
    }

    /// <summary>Uploads a CSV or XLSX file (up to 50 MB and 1,000,000 rows). The file is buffered in memory.</summary>
    public async Task<EmailList> UploadAsync(string filePath, ListUploadOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (filePath == null)
        {
            throw new ArgumentNullException(nameof(filePath));
        }
        using var file = File.OpenRead(filePath);
        return await UploadAsync(file, Path.GetFileName(filePath), options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Uploads CSV or XLSX content from a stream (read to the end, buffered in memory; the stream is not disposed).</summary>
    public async Task<EmailList> UploadAsync(Stream content, string fileName, ListUploadOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (content == null)
        {
            throw new ArgumentNullException(nameof(content));
        }
        if (string.IsNullOrEmpty(fileName))
        {
            throw new ArgumentException("fileName is required", nameof(fileName));
        }
        // Known limit: buffered so retries can resend it (the API caps files at 50 MB).
        byte[] bytes;
        using (var buffer = new MemoryStream())
        {
            await content.CopyToAsync(buffer, 81920, cancellationToken).ConfigureAwait(false);
            bytes = buffer.ToArray();
        }
        HttpContent Build()
        {
            var form = new MultipartFormDataContent("mailsfit-" + Guid.NewGuid().ToString("N"));
            AddText(form, "name", options?.Name);
            AddText(form, "email_column", options?.EmailColumn);
            AddText(form, "webhook_url", options?.WebhookUrl);
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(file, "file", fileName);
            return form;
        }
        using var res = await _transport.SendAsync(HttpMethod.Post, "/v1/lists", Build, null, Transport.Idempotency(null),
            HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
        var json = await res.Content.ReadBytesAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<EmailList>(json, Transport.Json) ?? throw new MailsFitException("mails.fit answered with an empty body");
        }
        catch (JsonException e)
        {
            throw new MailsFitException("Could not decode the API response", e);
        }
    }

    private static void AddText(MultipartFormDataContent form, string name, string? value)
    {
        if (value != null)
        {
            form.Add(new StringContent(value), name);
        }
    }

    /// <summary>Returns your 100 most recent lists.</summary>
    public async Task<IReadOnlyList<ListSummary>> ListAsync(CancellationToken cancellationToken = default)
    {
        var page = await _transport.SendJsonAsync<ListPage>(HttpMethod.Get, "/v1/lists", null, cancellationToken).ConfigureAwait(false);
        return page.Lists ?? Array.Empty<ListSummary>();
    }

    /// <summary>Returns a list with its progress.</summary>
    public Task<EmailList> GetAsync(string id, CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<EmailList>(HttpMethod.Get, PathOf(id), null, cancellationToken);

    /// <summary>Polls the list until it is <c>done</c> or <c>failed</c> (check <see cref="ListSummary.Status"/>).</summary>
    /// <param name="id">List code.</param>
    /// <param name="timeout">How long to poll; defaults to one hour.</param>
    /// <param name="cancellationToken">Cancels polling.</param>
    /// <exception cref="MailsFitTimeoutException">The list is still open after <paramref name="timeout"/>.</exception>
    public Task<EmailList> WaitUntilDoneAsync(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var path = PathOf(id);
        return _transport.PollAsync(ct => _transport.SendJsonAsync<EmailList>(HttpMethod.Get, path, null, ct), l => l.IsFinished,
            timeout ?? DefaultWaitTimeout, "list " + id, cancellationToken);
    }

    /// <summary>Streams the results CSV into <paramref name="destination"/>.</summary>
    /// <param name="id">List code.</param>
    /// <param name="destination">Where the CSV is written; not disposed.</param>
    /// <param name="filter"><c>all</c> (or null) or a comma list of deliverable, risky, undeliverable, unknown.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    public async Task DownloadToAsync(string id, Stream destination, string? filter = null, CancellationToken cancellationToken = default)
    {
        if (destination == null)
        {
            throw new ArgumentNullException(nameof(destination));
        }
        var query = new Dictionary<string, string?> { ["filter"] = filter };
        using var res = await _transport.SendAsync(HttpMethod.Get, PathOf(id) + "/download", null, query, null,
            HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        using var body = await res.Content.ReadStreamAsync(cancellationToken).ConfigureAwait(false);
        await body.CopyToAsync(destination, 81920, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns monitoring settings and run history.</summary>
    public Task<ListMonitor> GetMonitorAsync(string id, CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<ListMonitor>(HttpMethod.Get, PathOf(id) + "/monitor", null, cancellationToken);

    /// <summary>Re-verifies a finished list every 7 or 30 days.</summary>
    public Task<ListMonitor> SetMonitorAsync(string id, int intervalDays, CancellationToken cancellationToken = default)
    {
        if (intervalDays is not (7 or 30))
        {
            throw new ArgumentOutOfRangeException(nameof(intervalDays), "intervalDays must be 7 or 30");
        }
        return _transport.SendJsonAsync<ListMonitor>(HttpMethod.Put, PathOf(id) + "/monitor", new MonitorBody(intervalDays), cancellationToken);
    }

    /// <summary>Stops monitoring the list.</summary>
    public Task DeleteMonitorAsync(string id, CancellationToken cancellationToken = default) =>
        _transport.SendNoContentAsync(HttpMethod.Delete, PathOf(id) + "/monitor", cancellationToken);

    private static string PathOf(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            throw new ArgumentException("id is required", nameof(id));
        }
        return "/v1/lists/" + Transport.Encode(id);
    }

    private sealed record CreateBody(IReadOnlyList<string> Emails, string? Name, string? WebhookUrl);

    private sealed record MonitorBody(int IntervalDays);

    private sealed class ListPage
    {
        public IReadOnlyList<ListSummary>? Lists { get; set; }
    }
}
