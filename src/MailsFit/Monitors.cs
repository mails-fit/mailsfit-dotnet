using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MailsFit;

/// <summary>Blocklist monitors: an IP or domain checked every 6 hours at no credit cost.</summary>
public sealed class Monitors
{
    private readonly Transport _transport;

    internal Monitors(Transport transport) => _transport = transport;

    /// <summary>Returns your monitors and plan limits.</summary>
    public Task<MonitorList> ListAsync(CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<MonitorList>(HttpMethod.Get, "/v1/monitors", null, cancellationToken);

    /// <summary>Monitors a public IP or domain. Free-plan domains need <see cref="VerifyAsync"/> first.</summary>
    public Task<BlacklistMonitor> CreateAsync(string target, CancellationToken cancellationToken = default)
    {
        if (target == null)
        {
            throw new ArgumentNullException(nameof(target));
        }
        return _transport.SendJsonAsync<BlacklistMonitor>(HttpMethod.Post, "/v1/monitors", new CreateBody(target), cancellationToken);
    }

    /// <summary>Returns a monitor and its last 50 checks.</summary>
    public Task<MonitorDetail> GetAsync(long id, CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<MonitorDetail>(HttpMethod.Get, "/v1/monitors/" + id, null, cancellationToken);

    /// <summary>Stops monitoring.</summary>
    public Task DeleteAsync(long id, CancellationToken cancellationToken = default) =>
        _transport.SendNoContentAsync(HttpMethod.Delete, "/v1/monitors/" + id, cancellationToken);

    /// <summary>Checks the domain's TXT records for the monitor's <c>verify_record</c>.</summary>
    public Task<BlacklistMonitor> VerifyAsync(long id, CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<BlacklistMonitor>(HttpMethod.Post, "/v1/monitors/" + id + "/verify", null, cancellationToken);

    private sealed record CreateBody(string Target);
}
