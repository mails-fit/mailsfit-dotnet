using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MailsFit;

/// <summary>Queued person lookups (counts as an email-finder run, 20 per rolling 24 hours).</summary>
public sealed class FinderTasks
{
    private static readonly TimeSpan DefaultWaitTimeout = TimeSpan.FromMinutes(10);
    private readonly Transport _transport;

    internal FinderTasks(Transport transport) => _transport = transport;

    /// <summary>Queues a lookup; the request needs a domain or a company.</summary>
    public Task<QueuedRun> CreateAsync(FinderTaskRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null)
        {
            throw new ArgumentNullException(nameof(request));
        }
        if (string.IsNullOrEmpty(request.FirstName) || string.IsNullOrEmpty(request.LastName))
        {
            throw new ArgumentException("FirstName and LastName are required", nameof(request));
        }
        if (request.Domain == null && request.Company == null)
        {
            throw new ArgumentException("A finder task needs a Domain or a Company", nameof(request));
        }
        if (request.SourceUrl is { Length: > 512 })
        {
            throw new ArgumentException("SourceUrl may have at most 512 characters", nameof(request));
        }
        return _transport.SendJsonAsync<QueuedRun>(HttpMethod.Post, "/v1/finder/tasks", request, cancellationToken);
    }

    /// <summary>Returns a task with its status and results.</summary>
    public Task<FinderTask> GetAsync(long id, CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<FinderTask>(HttpMethod.Get, "/v1/finder/tasks/" + id, null, cancellationToken);

    /// <summary>Polls the task until it is <c>done</c> or <c>failed</c>.</summary>
    /// <param name="id">Task id.</param>
    /// <param name="timeout">How long to poll; defaults to 10 minutes.</param>
    /// <param name="cancellationToken">Cancels polling.</param>
    /// <exception cref="MailsFitTimeoutException">The task is still open after <paramref name="timeout"/>.</exception>
    public Task<FinderTask> WaitUntilDoneAsync(long id, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        _transport.PollAsync(ct => GetAsync(id, ct), t => t.IsFinished, timeout ?? DefaultWaitTimeout, "finder task " + id, cancellationToken);
}
