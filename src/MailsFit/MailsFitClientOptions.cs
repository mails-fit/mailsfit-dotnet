using System;

namespace MailsFit;

/// <summary>Client settings. All are optional.</summary>
public sealed class MailsFitClientOptions
{
    /// <summary>API key starting with <c>mf_live_</c>; defaults to the <c>MAILSFIT_API_KEY</c> environment variable.</summary>
    public string? ApiKey { get; set; }

    /// <summary>API address; https only unless <see cref="AllowInsecureHttp"/> is set.</summary>
    public string BaseUrl { get; set; } = MailsFitClient.DefaultBaseUrl;

    /// <summary>Per-request timeout. Defaults to 30 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Retries of 429/503 answers and of failed GET requests. Defaults to 2.</summary>
    public int MaxRetries { get; set; } = 2;

    /// <summary>Permit a plain <c>http://</c> base URL, for tests against a local server.</summary>
    public bool AllowInsecureHttp { get; set; }

    /// <summary>Pause between polls of <c>VerifyAsync</c> and the <c>WaitUntilDoneAsync</c> helpers. Defaults to 2 seconds.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);
}
