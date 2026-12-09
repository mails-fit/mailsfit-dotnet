using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MailsFit;

/// <summary>
/// REST hooks for Zapier, Make and similar tools. Deliveries are signed; check them with
/// <see cref="Webhooks.VerifyWebhookSignature(string, string, string, string, TimeSpan?)"/>.
/// </summary>
public sealed class Hooks
{
    private readonly Transport _transport;

    internal Hooks(Transport transport) => _transport = transport;

    /// <summary>Subscribes a public https URL to an event.</summary>
    public Task<Hook> SubscribeAsync(string targetUrl, HookEvent hookEvent, CancellationToken cancellationToken = default)
    {
        if (targetUrl == null)
        {
            throw new ArgumentNullException(nameof(targetUrl));
        }
        var name = hookEvent switch
        {
            HookEvent.ListCompleted => "list.completed",
            HookEvent.VerifyCompleted => "verify.completed",
            HookEvent.ListMonitorChanged => "list.monitor_changed",
            HookEvent.MonitorChanged => "monitor.changed",
            _ => throw new ArgumentOutOfRangeException(nameof(hookEvent)),
        };
        return _transport.SendJsonAsync<Hook>(HttpMethod.Post, "/v1/hooks", new SubscribeBody(targetUrl, name), cancellationToken);
    }

    /// <summary>Deletes a subscription.</summary>
    public Task UnsubscribeAsync(long id, CancellationToken cancellationToken = default) =>
        _transport.SendNoContentAsync(HttpMethod.Delete, "/v1/hooks/" + id, cancellationToken);

    private sealed record SubscribeBody(string TargetUrl, string Event);
}
