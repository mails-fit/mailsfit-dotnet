using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MailsFit;

/// <summary>Inbox placement tests: send a message with the token to every seed, then call <see cref="MarkSentAsync"/>.</summary>
public sealed class PlacementTests
{
    private readonly Transport _transport;

    internal PlacementTests(Transport transport) => _transport = transport;

    /// <summary>Returns your placement tests.</summary>
    public async Task<IReadOnlyList<PlacementTest>> ListAsync(CancellationToken cancellationToken = default)
    {
        var page = await _transport.SendJsonAsync<Page>(HttpMethod.Get, "/v1/placement-tests", null, cancellationToken).ConfigureAwait(false);
        return page.Data ?? Array.Empty<PlacementTest>();
    }

    /// <summary>Starts a test; returns its token and seed addresses.</summary>
    public Task<PlacementTest> CreateAsync(CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<PlacementTest>(HttpMethod.Post, "/v1/placement-tests", null, cancellationToken);

    /// <summary>Returns a test report.</summary>
    public Task<PlacementTest> GetAsync(long id, CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<PlacementTest>(HttpMethod.Get, "/v1/placement-tests/" + id, null, cancellationToken);

    /// <summary>Confirms the test message was sent; seeds are searched for 30 minutes from now. Idempotent.</summary>
    public Task<PlacementTest> MarkSentAsync(long id, CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<PlacementTest>(HttpMethod.Post, "/v1/placement-tests/" + id + "/sent", null, cancellationToken);

    private sealed class Page
    {
        public IReadOnlyList<PlacementTest>? Data { get; set; }
    }
}
