using System;

namespace MailsFit;

/// <summary>Optional settings of <c>VerifyAsync</c>, <c>VerifyNoWaitAsync</c> and <c>VerifyBatchAsync</c>.</summary>
public sealed class VerifyOptions
{
    /// <summary>How long the server waits for the probe before answering pending, 0 to 25 seconds.</summary>
    public int? WaitSeconds { get; set; }

    /// <summary>Makes retries charge once; at most 200 characters (190 for batches). When unset a random key is generated per call and reused by its retries.</summary>
    public string? IdempotencyKey { get; set; }

    /// <summary>How long <c>VerifyAsync</c> polls a pending result. Defaults to 5 minutes.</summary>
    public TimeSpan? Timeout { get; set; }
}

/// <summary>Optional fields of a list file upload.</summary>
public sealed class ListUploadOptions
{
    /// <summary>List name.</summary>
    public string? Name { get; set; }

    /// <summary>Header name or 0-based index of the address column; detected when unset.</summary>
    public string? EmailColumn { get; set; }

    /// <summary>https URL notified with <c>list.completed</c>.</summary>
    public string? WebhookUrl { get; set; }
}

/// <summary>A person to look up. Set <see cref="Domain"/>, <see cref="Company"/>, or both.</summary>
public sealed class FinderTaskRequest
{
    /// <summary>First name (required).</summary>
    public string FirstName { get; set; } = "";

    /// <summary>Last name (required).</summary>
    public string LastName { get; set; } = "";

    /// <summary>Company name, looked up when no domain is sent.</summary>
    public string? Company { get; set; }

    /// <summary>Company domain.</summary>
    public string? Domain { get; set; }

    /// <summary>Job title.</summary>
    public string? Title { get; set; }

    /// <summary>https URL where the person was seen, at most 512 characters.</summary>
    public string? SourceUrl { get; set; }
}

/// <summary>Events a REST hook can subscribe to.</summary>
public enum HookEvent
{
    /// <summary><c>list.completed</c>: a list finished (lists scope).</summary>
    ListCompleted,

    /// <summary><c>verify.completed</c>: a /v1/verify request finished (verify scope).</summary>
    VerifyCompleted,

    /// <summary><c>list.monitor_changed</c>: a list monitoring run found changes (lists scope).</summary>
    ListMonitorChanged,

    /// <summary><c>monitor.changed</c>: a blocklist monitor found a listing or delisting (verify scope).</summary>
    MonitorChanged,
}
