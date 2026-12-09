using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MailsFit;

/// <summary>
/// Public DNS and deliverability tools (no key needed, limited per client IP), plus the email
/// finder and domain search (verify scope, 20 runs per tool per rolling 24 hours).
/// </summary>
public sealed class Tools
{
    private readonly Transport _transport;

    internal Tools(Transport transport) => _transport = transport;

    /// <summary>Runs a public tool.</summary>
    /// <param name="slug"><c>mx-lookup</c>, <c>dns-lookup</c>, <c>spf-checker</c>, <c>dkim-checker</c>, <c>dmarc-checker</c>, <c>blacklist-checker</c> or <c>spam-trap-checker</c>.</param>
    /// <param name="parameters">Query parameters: <c>q</c> (domain, address or IP) and, for dkim-checker, <c>selector</c>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public Task<ToolResult> RunAsync(string slug, IReadOnlyDictionary<string, string?> parameters, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(slug))
        {
            throw new ArgumentException("slug is required", nameof(slug));
        }
        if (parameters == null)
        {
            throw new ArgumentNullException(nameof(parameters));
        }
        return _transport.SendJsonAsync<ToolResult>(HttpMethod.Get, "/v1/tools/" + Transport.Encode(slug), null, cancellationToken, parameters);
    }

    /// <summary>Spam-trap risk of an address or domain: a risk indicator, never a verdict.</summary>
    public async Task<SpamTrapResult> SpamTrapCheckerAsync(string q, CancellationToken cancellationToken = default)
    {
        if (q == null)
        {
            throw new ArgumentNullException(nameof(q));
        }
        var res = await _transport.SendJsonAsync<SpamTrapResponse>(HttpMethod.Get, "/v1/tools/spam-trap-checker", null, cancellationToken,
            new Dictionary<string, string?> { ["q"] = q }).ConfigureAwait(false);
        return res.Result ?? new SpamTrapResult();
    }

    /// <summary>Starts a search for a person's address; poll it with <see cref="GetRunAsync"/>.</summary>
    /// <param name="firstName">First name.</param>
    /// <param name="lastName">Last name.</param>
    /// <param name="domainOrCompany">The company domain, or the company name (the run looks the domain up).</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public Task<QueuedRun> EmailFinderAsync(string firstName, string lastName, string domainOrCompany, CancellationToken cancellationToken = default)
    {
        if (firstName == null || lastName == null || domainOrCompany == null)
        {
            throw new ArgumentException("firstName, lastName and domainOrCompany are required");
        }
        return _transport.SendJsonAsync<QueuedRun>(HttpMethod.Post, "/v1/tools/email-finder", new FinderBody(firstName, lastName, domainOrCompany),
            cancellationToken);
    }

    /// <summary>Starts a search for public addresses on a domain; poll it with <see cref="GetRunAsync"/>.</summary>
    public Task<QueuedRun> DomainSearchAsync(string domain, CancellationToken cancellationToken = default)
    {
        if (domain == null)
        {
            throw new ArgumentNullException(nameof(domain));
        }
        return _transport.SendJsonAsync<QueuedRun>(HttpMethod.Post, "/v1/tools/domain-search", new DomainBody(domain), cancellationToken);
    }

    /// <summary>A finder or domain-search run and its results, as JSON (its shape depends on the tool).</summary>
    public Task<JsonElement> GetRunAsync(long id, CancellationToken cancellationToken = default) =>
        _transport.SendJsonAsync<JsonElement>(HttpMethod.Get, "/v1/tools/runs/" + id, null, cancellationToken);

    private sealed record FinderBody(string FirstName, string LastName, string Domain);

    private sealed record DomainBody(string Domain);

    private sealed class SpamTrapResponse
    {
        public SpamTrapResult? Result { get; set; }
    }
}
