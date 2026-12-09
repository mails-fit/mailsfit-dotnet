// Response models. Unknown JSON fields are ignored; every field may be null.
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MailsFit;

/// <summary>Result of one address check. <c>state</c> is <c>done</c> or <c>pending</c>.</summary>
public class Verification
{
    /// <summary>Verification id; poll pending results with it.</summary>
    public long? Id { get; set; }

    /// <summary><c>done</c> or <c>pending</c>.</summary>
    public string? State { get; set; }

    /// <summary>The checked address.</summary>
    public string? Email { get; set; }

    /// <summary><c>deliverable</c>, <c>risky</c>, <c>undeliverable</c> or <c>unknown</c>.</summary>
    public string? Status { get; set; }

    /// <summary>Why the status was given, for example <c>accepted</c> or <c>user_unknown</c>.</summary>
    public string? Reason { get; set; }

    /// <summary>Confidence 0 to 100.</summary>
    public int? Score { get; set; }

    /// <summary>Typo fix, for example jane@gmail.com for jane@gmial.com.</summary>
    public string? Suggestion { get; set; }

    /// <summary>Same value as suggestion.</summary>
    public string? DidYouMean { get; set; }

    /// <summary>Disposable provider.</summary>
    public bool? Disposable { get; set; }

    /// <summary>Free mail provider.</summary>
    public bool? Free { get; set; }

    /// <summary>Role address such as info@.</summary>
    public bool? Role { get; set; }

    /// <summary>Domain accepts every address; null when unknown.</summary>
    public bool? CatchAll { get; set; }

    /// <summary>Domain publishes MX hosts; null when DNS was not read.</summary>
    public bool? MxFound { get; set; }

    /// <summary><c>google</c>, <c>microsoft</c>, <c>yahoo</c>, <c>mimecast</c> or <c>other</c>.</summary>
    public string? MxGroup { get; set; }

    /// <summary>Same value as mxGroup.</summary>
    public string? SmtpProvider { get; set; }

    /// <summary>MX host that was probed.</summary>
    public string? MxHost { get; set; }

    /// <summary>SMTP reply code.</summary>
    public int? SmtpCode { get; set; }

    /// <summary>Spam-trap risk indicators; a signal, never a verdict.</summary>
    public IReadOnlyList<string>? SpamTrapRisk { get; set; }

    /// <summary>True when the check finished.</summary>
    [JsonIgnore] public bool IsDone => State == "done";

    /// <summary>True while the check is still running.</summary>
    [JsonIgnore] public bool IsPending => State == "pending";
}

/// <summary>Machine-readable error code and human message.</summary>
public sealed class ErrorDetail
{
    /// <summary>Stable error code.</summary>
    public string? Code { get; set; }

    /// <summary>Human readable message.</summary>
    public string? Message { get; set; }
}

/// <summary>One item of a batch: a verification, or an error when that address was not charged.</summary>
public sealed class BatchItem : Verification
{
    /// <summary>Set when this address was refused and not charged.</summary>
    public ErrorDetail? Error { get; set; }

    /// <summary>True when this address was refused (see <see cref="Error"/>).</summary>
    [JsonIgnore] public bool IsError => Error != null;
}

/// <summary>Batch result: one item per address, in request order.</summary>
public sealed class BatchVerification
{
    /// <summary>One item per address, in order.</summary>
    public IReadOnlyList<BatchItem>? Results { get; set; }

    /// <summary>Items still checking; poll their ids.</summary>
    public int? Pending { get; set; }
}

/// <summary>Credit balance.</summary>
public sealed class Credits
{
    /// <summary>Credits left.</summary>
    public long? Balance { get; set; }
}

/// <summary>Per-status counts of a list.</summary>
public sealed class Progress
{
    /// <summary>Not yet checked.</summary>
    public long? Pending { get; set; }

    /// <summary>Queued for checking.</summary>
    public long? Queued { get; set; }

    /// <summary>Deliverable.</summary>
    public long? Deliverable { get; set; }

    /// <summary>Risky.</summary>
    public long? Risky { get; set; }

    /// <summary>Undeliverable.</summary>
    public long? Undeliverable { get; set; }

    /// <summary>Unknown.</summary>
    public long? Unknown { get; set; }
}

/// <summary>A list as shown in the list index.</summary>
public class ListSummary
{
    /// <summary>Opaque 8-character list code.</summary>
    public string? Id { get; set; }

    /// <summary>List name.</summary>
    public string? Name { get; set; }

    /// <summary><c>ingesting</c>, <c>processing</c>, <c>paused</c>, <c>done</c> or <c>failed</c>.</summary>
    public string? Status { get; set; }

    /// <summary>Rows in the upload.</summary>
    public long? Rows { get; set; }

    /// <summary>Distinct addresses.</summary>
    public long? UniqueEmails { get; set; }

    /// <summary>RFC 3339 creation time.</summary>
    public string? CreatedAt { get; set; }

    /// <summary>RFC 3339 finish time, or null.</summary>
    public string? FinishedAt { get; set; }

    /// <summary>True when the list is <c>done</c> or <c>failed</c>.</summary>
    [JsonIgnore] public bool IsFinished => Status == "done" || Status == "failed";
}

/// <summary>A list with its progress.</summary>
public sealed class EmailList : ListSummary
{
    /// <summary>Why processing paused, for example no credits.</summary>
    public string? PauseReason { get; set; }

    /// <summary>Why the list failed.</summary>
    public string? Error { get; set; }

    /// <summary>Per-status counts.</summary>
    public Progress? Progress { get; set; }

    /// <summary>Estimated seconds left; null while estimating.</summary>
    public long? EtaSeconds { get; set; }
}

/// <summary>One list re-verification run.</summary>
public sealed class ListMonitorRun
{
    /// <summary>Run id.</summary>
    public long? Id { get; set; }

    /// <summary>Addresses checked.</summary>
    public long? Checked { get; set; }

    /// <summary>Results reused.</summary>
    public long? Reused { get; set; }

    /// <summary>Addresses probed again.</summary>
    public long? Probed { get; set; }

    /// <summary>Addresses whose status changed.</summary>
    public long? Changed { get; set; }

    /// <summary>Newly undeliverable addresses.</summary>
    public long? NewlyUndeliverable { get; set; }

    /// <summary>Changes not applied for lack of credits.</summary>
    public long? Unpaid { get; set; }

    /// <summary><c>running</c>, <c>done</c> or <c>skipped</c>.</summary>
    public string? Status { get; set; }

    /// <summary>Run note.</summary>
    public string? Note { get; set; }

    /// <summary>Start time.</summary>
    public string? StartedAt { get; set; }

    /// <summary>Finish time, or null.</summary>
    public string? FinishedAt { get; set; }
}

/// <summary>List monitoring state and run history.</summary>
public sealed class ListMonitor
{
    /// <summary>Monitoring settings, or null when the list is not monitored.</summary>
    public JsonElement? Monitor { get; set; }

    /// <summary>Run history (absent in the response to a settings change).</summary>
    public IReadOnlyList<ListMonitorRun>? Runs { get; set; }
}

/// <summary>A REST hook subscription.</summary>
public sealed class Hook
{
    /// <summary>Subscription id.</summary>
    public long? Id { get; set; }

    /// <summary>Event name.</summary>
    public string? Event { get; set; }

    /// <summary>Where deliveries are posted.</summary>
    public string? TargetUrl { get; set; }
}

/// <summary>A blocklist entry.</summary>
public sealed class Listing
{
    /// <summary>Blocklist zone.</summary>
    public string? Zone { get; set; }

    /// <summary>The IP or domain the list answered for.</summary>
    public string? Subject { get; set; }

    /// <summary>Delisting URL, or null.</summary>
    public string? Delist { get; set; }
}

/// <summary>An IP or domain watched on public blocklists.</summary>
public sealed class BlacklistMonitor
{
    /// <summary>Monitor id.</summary>
    public long? Id { get; set; }

    /// <summary><c>ip</c> or <c>domain</c>.</summary>
    public string? Kind { get; set; }

    /// <summary>The IP or domain.</summary>
    public string? Target { get; set; }

    /// <summary>Current listings.</summary>
    public IReadOnlyList<Listing>? Listed { get; set; }

    /// <summary>Last check, or null.</summary>
    public string? LastCheckedAt { get; set; }

    /// <summary>Next check.</summary>
    public string? NextCheckAt { get; set; }

    /// <summary>Creation time.</summary>
    public string? CreatedAt { get; set; }

    /// <summary>Only verified monitors are checked.</summary>
    public bool? Verified { get; set; }

    /// <summary>TXT record to publish while unverified.</summary>
    public string? VerifyRecord { get; set; }
}

/// <summary>Your monitors and plan limits.</summary>
public sealed class MonitorList
{
    /// <summary>Monitors.</summary>
    public IReadOnlyList<BlacklistMonitor>? Data { get; set; }

    /// <summary>Monitors allowed on your plan.</summary>
    public int? Limit { get; set; }

    /// <summary>Hours between checks.</summary>
    public int? IntervalHours { get; set; }
}

/// <summary>One blocklist check.</summary>
public sealed class MonitorCheck
{
    /// <summary>Check time.</summary>
    public string? CheckedAt { get; set; }

    /// <summary>Zones listing the target.</summary>
    public IReadOnlyList<string>? Listed { get; set; }

    /// <summary>Newly listed zones.</summary>
    public IReadOnlyList<string>? Added { get; set; }

    /// <summary>Zones that delisted the target.</summary>
    public IReadOnlyList<string>? Removed { get; set; }

    /// <summary>Lists that did not answer.</summary>
    public int? Unanswered { get; set; }
}

/// <summary>A monitor and its last 50 checks.</summary>
public sealed class MonitorDetail
{
    /// <summary>The monitor.</summary>
    public BlacklistMonitor? Monitor { get; set; }

    /// <summary>Recent checks, newest first.</summary>
    public IReadOnlyList<MonitorCheck>? Checks { get; set; }
}

/// <summary>Company data read from the domain home page. Untrusted text: escape before rendering.</summary>
public sealed class EnrichmentCompany
{
    /// <summary>Company name.</summary>
    public string? Name { get; set; }

    /// <summary>Description.</summary>
    public string? Description { get; set; }

    /// <summary>Logo URL.</summary>
    public string? Logo { get; set; }

    /// <summary>Favicon URL.</summary>
    public string? Favicon { get; set; }

    /// <summary>Pairs of [network, url].</summary>
    public IReadOnlyList<IReadOnlyList<string>>? Socials { get; set; }
}

/// <summary>Mail setup of the domain.</summary>
public sealed class EnrichmentMail
{
    /// <summary>MX hosts.</summary>
    public IReadOnlyList<string>? MxHosts { get; set; }

    /// <summary>Mail provider.</summary>
    public string? Provider { get; set; }

    /// <summary><c>ok</c>, <c>warning</c>, <c>error</c> or <c>missing</c>.</summary>
    public string? Spf { get; set; }

    /// <summary>DMARC summary.</summary>
    public string? Dmarc { get; set; }

    /// <summary>DKIM selectors found.</summary>
    public IReadOnlyList<string>? DkimSelectors { get; set; }
}

/// <summary>Gravatar presence of the given address.</summary>
public sealed class EnrichmentGravatar
{
    /// <summary>Address looked up.</summary>
    public string? Email { get; set; }

    /// <summary>Whether a Gravatar exists; null when unknown.</summary>
    public bool? Exists { get; set; }

    /// <summary>Gravatar URL.</summary>
    public string? Url { get; set; }
}

/// <summary>Public data about a domain.</summary>
public sealed class Enrichment
{
    /// <summary>The domain.</summary>
    public string? Domain { get; set; }

    /// <summary>Website URL that was read.</summary>
    public string? Website { get; set; }

    /// <summary>Why the website could not be read.</summary>
    public string? WebsiteError { get; set; }

    /// <summary>Company data (untrusted text).</summary>
    public EnrichmentCompany? Company { get; set; }

    /// <summary>Mail setup.</summary>
    public EnrichmentMail? Mail { get; set; }

    /// <summary>Free mail provider domain.</summary>
    public bool? FreeProvider { get; set; }

    /// <summary>Disposable domain.</summary>
    public bool? Disposable { get; set; }

    /// <summary>When the data was read.</summary>
    public string? FetchedAt { get; set; }

    /// <summary>Answered from cache.</summary>
    public bool? Cached { get; set; }

    /// <summary>Gravatar presence when an email was sent.</summary>
    public EnrichmentGravatar? Gravatar { get; set; }

    /// <summary>Whether a credit was charged.</summary>
    public bool? Charged { get; set; }
}

/// <summary>A seed mailbox of a placement test.</summary>
public sealed class PlacementSeed
{
    /// <summary>Seed name.</summary>
    public string? Name { get; set; }

    /// <summary>Mailbox provider.</summary>
    public string? Provider { get; set; }

    /// <summary>Seed address to send to.</summary>
    public string? Address { get; set; }

    /// <summary><c>inbox</c>, <c>promotions</c>, <c>updates</c>, <c>spam</c>, <c>missing</c>, <c>error</c> or null.</summary>
    public string? Folder { get; set; }

    /// <summary>SPF result.</summary>
    public string? Spf { get; set; }

    /// <summary>DKIM result.</summary>
    public string? Dkim { get; set; }

    /// <summary>DMARC result.</summary>
    public string? Dmarc { get; set; }

    /// <summary>When the message was found.</summary>
    public string? FoundAt { get; set; }
}

/// <summary>An inbox placement test.</summary>
public sealed class PlacementTest
{
    /// <summary>Test id.</summary>
    public long? Id { get; set; }

    /// <summary>Put it in the subject or body of the message sent to every seed.</summary>
    public string? Token { get; set; }

    /// <summary><c>waiting</c> or <c>done</c>.</summary>
    public string? Status { get; set; }

    /// <summary>Inbox 100, Gmail tab 75, spam or missing 0.</summary>
    public int? Score { get; set; }

    /// <summary>Creation time.</summary>
    public string? CreatedAt { get; set; }

    /// <summary>End of the search window.</summary>
    public string? ExpiresAt { get; set; }

    /// <summary>Seed mailboxes.</summary>
    public IReadOnlyList<PlacementSeed>? Seeds { get; set; }

    /// <summary>When the send was confirmed.</summary>
    public string? SentAt { get; set; }
}

/// <summary>Result of a public DNS or deliverability tool.</summary>
public sealed class ToolResult
{
    /// <summary>Tool slug.</summary>
    public string? Tool { get; set; }

    /// <summary>Tool-specific result.</summary>
    public JsonElement? Result { get; set; }
}

/// <summary>One spam-trap risk signal.</summary>
public sealed class SpamTrapSignal
{
    /// <summary>Signal code.</summary>
    public string? Code { get; set; }

    /// <summary>Signal risk.</summary>
    public string? Risk { get; set; }

    /// <summary>Human detail.</summary>
    public string? Detail { get; set; }
}

/// <summary>Spam-trap risk of an address or domain. A risk indicator, never a verdict.</summary>
public sealed class SpamTrapResult
{
    /// <summary><c>none</c>, <c>low</c>, <c>medium</c> or <c>high</c>.</summary>
    public string? Risk { get; set; }

    /// <summary>Signals found.</summary>
    public IReadOnlyList<SpamTrapSignal>? Signals { get; set; }

    /// <summary>Domain registration date.</summary>
    public string? Registered { get; set; }

    /// <summary>Domain age in days.</summary>
    public int? RegisteredDays { get; set; }

    /// <summary>Name servers.</summary>
    public IReadOnlyList<string>? Ns { get; set; }

    /// <summary>MX hosts.</summary>
    public IReadOnlyList<string>? Mx { get; set; }
}

/// <summary>A started finder run or queued task; poll it by id.</summary>
public sealed class QueuedRun
{
    /// <summary>Run or task id.</summary>
    public long? Id { get; set; }

    /// <summary>Path to poll.</summary>
    public string? StatusUrl { get; set; }
}

/// <summary>A candidate address of a person lookup.</summary>
public sealed class FinderResult
{
    /// <summary>Address.</summary>
    public string? Email { get; set; }

    /// <summary>Verdict, <c>pending</c> or <c>known</c>.</summary>
    public string? Status { get; set; }

    /// <summary>Confidence 0 to 100.</summary>
    public int? Score { get; set; }

    /// <summary><c>pattern</c>, <c>search</c>, <c>github</c>, <c>site</c> or <c>extension</c>.</summary>
    public string? Source { get; set; }

    /// <summary>Where it was found.</summary>
    public string? SourceUrl { get; set; }
}

/// <summary>A queued person lookup.</summary>
public sealed class FinderTask
{
    /// <summary>Task id.</summary>
    public long? Id { get; set; }

    /// <summary><c>queued</c>, <c>running</c>, <c>done</c> or <c>failed</c>.</summary>
    public string? Status { get; set; }

    /// <summary>Company domain (resolved from the company name when none was sent).</summary>
    public string? Domain { get; set; }

    /// <summary>Why the task failed.</summary>
    public string? Error { get; set; }

    /// <summary>Candidate addresses.</summary>
    public IReadOnlyList<FinderResult>? Results { get; set; }

    /// <summary>True when the task is <c>done</c> or <c>failed</c>.</summary>
    [JsonIgnore] public bool IsFinished => Status == "done" || Status == "failed";
}
