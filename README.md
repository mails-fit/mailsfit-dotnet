<p align="center">
  <a href="https://mails.fit"><img src="https://raw.githubusercontent.com/mails-fit/mailsfit-dotnet/main/assets/logo.png" width="96" height="96" alt="mails.fit logo"></a>
</p>

# mails.fit .NET SDK – Email Verification API client

[![NuGet version](https://img.shields.io/nuget/v/MailsFit)](https://www.nuget.org/packages/MailsFit)
[![NuGet downloads](https://img.shields.io/nuget/dt/MailsFit)](https://www.nuget.org/packages/MailsFit)
[![CI](https://github.com/mails-fit/mailsfit-dotnet/actions/workflows/ci.yml/badge.svg)](https://github.com/mails-fit/mailsfit-dotnet/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/mails-fit/mailsfit-dotnet/blob/main/LICENSE)

The official .NET client for the [mails.fit](https://mails.fit) email verification API. Verify
email addresses in real time or clean whole email lists in bulk: every address gets an SMTP
mailbox check plus catch-all, disposable, role-account and typo detection. The same client finds
email addresses with the email finder and domain search, runs DNS, SPF, DKIM, DMARC and blacklist
checks, watches your IPs and domains on blocklists, runs inbox placement tests, and verifies signed
webhooks. mails.fit also runs an MCP server, so AI assistants can verify email addresses too.

Targets `net8.0` and `netstandard2.0`; async with `CancellationToken`, System.Text.Json, nullable
annotations, SourceLink, typed errors and automatic retries. Works with `IHttpClientFactory`.

## Why mails.fit

- **Clear verdicts.** Each address comes back `deliverable`, `risky`, `undeliverable` or `unknown`,
  with a reason, a 0–100 score, disposable / role / free / catch-all flags and a typo suggestion.
  See what is checked on [mails.fit](https://mails.fit).
- **Bulk email list cleaning.** Send addresses or upload a CSV/XLSX file, get a webhook when the
  list is done, download only the rows you want, and re-verify the list every 7 or 30 days.
- **Find and check, not just verify.** Email finder, domain search, domain enrichment, DNS / SPF /
  DKIM / DMARC / blacklist / spam-trap tools, blacklist monitors and inbox placement tests share
  one API key.
- **Start free.** Every account starts with 100 free credits, no credit card needed; pack credits
  never expire. See [pricing](https://mails.fit/pricing).
- **Documented API.** Guides at [mails.fit/docs](https://mails.fit/docs) and the full REST
  reference at [mails.fit/docs/api](https://mails.fit/docs/api).

## Install

```bash
dotnet add package MailsFit
```

Create an API key in the [mails.fit dashboard](https://mails.fit) and set it as
`MAILSFIT_API_KEY`.

## Quickstart

```csharp
using MailsFit;

using var client = new MailsFitClient(); // reads MAILSFIT_API_KEY

var result = await client.VerifyAsync("jane@example.com");
Console.WriteLine($"{result.Status} {result.Reason} {result.Score}"); // deliverable accepted 95
```

### Dependency injection

`MailsFitClient` works as a typed client with `IHttpClientFactory`:

```csharp
services.AddSingleton(new MailsFitClientOptions { ApiKey = configuration["MailsFit:ApiKey"] });
services.AddHttpClient<MailsFitClient>();
```

An injected `HttpClient` is never disposed by the SDK, and its `BaseAddress` and `Timeout` are not
used: the SDK builds absolute URLs and applies `MailsFitClientOptions.Timeout` per request.

## Features

### Verify email addresses

`VerifyAsync` waits for the final result, polling if the SMTP check takes a while.
`VerifyBatchAsync` checks up to 100 addresses in one call.

```csharp
var r = await client.VerifyAsync("jane@gmial.com");
if (r.Suggestion is not null) Console.WriteLine($"Did you mean {r.Suggestion}?");
Console.WriteLine($"{r.Disposable} {r.Role} {r.Free} {r.CatchAll}");

var batch = await client.VerifyBatchAsync(["a@example.com", "b@example.com"]);
var credits = await client.GetCreditsAsync(); // credits.Balance
```

### Bulk email list cleaning

Create a list from addresses or upload a CSV/XLSX file, wait for it, then download the results as
CSV, filtered to the rows you want.

```csharp
var list = await client.Lists.CreateAsync(["a@example.com", "b@example.com"], "Leads");
// or: await client.Lists.UploadAsync("leads.csv", new ListUploadOptions { Name = "Leads", EmailColumn = "Email" });
var done = await client.Lists.WaitUntilDoneAsync(list.Id!);
await using var csv = File.Create("deliverable.csv");
await client.Lists.DownloadToAsync(done.Id!, csv, filter: "deliverable");

// Re-verify the list every 30 days and get "list.monitor_changed" events.
await client.Lists.SetMonitorAsync(done.Id!, 30);
```

### Email finder

Find a person's work address from their name and a domain (or a company name). The run is queued;
poll it with `Tools.GetRunAsync`, or use finder tasks with a wait helper.

```csharp
var run = await client.Tools.EmailFinderAsync("Jane", "Doe", "example.com");
var found = await client.Tools.GetRunAsync(run.Id!.Value); // JsonElement

var task = await client.FinderTasks.CreateAsync(
    new FinderTaskRequest { FirstName = "Jane", LastName = "Doe", Company = "Example Inc" });
var finished = await client.FinderTasks.WaitUntilDoneAsync(task.Id!.Value);
foreach (var f in finished.Results ?? [])
    Console.WriteLine($"{f.Email} {f.Status} {f.Score}");
```

### Domain search

```csharp
var search = await client.Tools.DomainSearchAsync("example.com");
var addresses = await client.Tools.GetRunAsync(search.Id!.Value);
```

### DNS, SPF, DKIM, DMARC and blacklist checks

Seven public tools need no API key and use no credits (they are rate-limited per client IP):
`mx-lookup`, `dns-lookup`, `spf-checker`, `dkim-checker`, `dmarc-checker`, `blacklist-checker`
and `spam-trap-checker`.

```csharp
var spf = await client.Tools.RunAsync("spf-checker", new Dictionary<string, string?> { ["q"] = "example.com" });
var dkim = await client.Tools.RunAsync("dkim-checker",
    new Dictionary<string, string?> { ["q"] = "example.com", ["selector"] = "google" });
var listed = await client.Tools.RunAsync("blacklist-checker", new Dictionary<string, string?> { ["q"] = "203.0.113.7" });
var trap = await client.Tools.SpamTrapCheckerAsync("info@example.com");
Console.WriteLine($"{spf.Result} {trap.Risk}");
```

### Webhooks and signature verification

Subscribe a URL to an event (`ListCompleted`, `VerifyCompleted`, `MonitorChanged`,
`ListMonitorChanged`):

```csharp
var hook = await client.Hooks.SubscribeAsync("https://example.com/hooks/mailsfit", HookEvent.ListCompleted);
```

Deliveries (account webhooks and REST hooks) carry `X-Mailsfit-Timestamp` and
`X-Mailsfit-Signature: sha256=<hex HMAC-SHA256 of "{timestamp}.{body}">`. Check them against the
raw request body, before parsing it:

```csharp
// ASP.NET Core minimal API
app.MapPost("/hooks/mailsfit", async (HttpRequest request) =>
{
    using var reader = new StreamReader(request.Body);
    var body = await reader.ReadToEndAsync();
    var ok = Webhooks.VerifyWebhookSignature(
        body,
        request.Headers["X-Mailsfit-Signature"],
        Environment.GetEnvironmentVariable("MAILSFIT_WEBHOOK_SECRET"),
        request.Headers["X-Mailsfit-Timestamp"]); // rejects timestamps more than 5 minutes off; pass a TimeSpan to change
    return ok ? Results.Ok() : Results.Unauthorized();
});
```

### Blacklist monitors

Watch an IP or domain on public blocklists and get `monitor.changed` events when it is listed or
delisted.

```csharp
var monitor = await client.Monitors.CreateAsync("example.com");
var detail = await client.Monitors.GetAsync(monitor.Id!.Value); // detail.Checks: the last 50 checks
await client.Monitors.VerifyAsync(monitor.Id!.Value); // prove domain ownership via the TXT record in VerifyRecord
```

### Inbox placement tests

See whether your message lands in the inbox, a tab or spam at the major mailbox providers.

```csharp
var test = await client.PlacementTests.CreateAsync();
// Send your message to every address in test.Seeds with test.Token in the subject or body, then:
await client.PlacementTests.MarkSentAsync(test.Id!.Value);
var report = await client.PlacementTests.GetAsync(test.Id!.Value); // Status "done", Score and per-seed Folder
```

### Domain enrichment

```csharp
var info = await client.EnrichAsync("example.com"); // company, website and mail setup of a domain
```

## Errors, retries and idempotency

All errors derive from `MailsFitException`. API error responses are `ApiException` subclasses
carrying `StatusCode`, `Code`, `Message` and `RequestId`:

| Status | Exception |
|---|---|
| 401 | `AuthenticationException` |
| 402 | `InsufficientCreditsException` |
| 403 | `PermissionException` |
| 404 | `NotFoundException` |
| 400, 422 | `ValidationException` |
| 429 | `RateLimitException` (`RetryAfter`) |
| others | `ApiException` |

Request timeouts and polling helpers that give up (`VerifyAsync` on a pending check,
`WaitUntilDoneAsync`) throw `MailsFitTimeoutException`; the work may still finish, so fetch it
again by id later. Connection failures are `MailsFitException`. Cancelling your
`CancellationToken` throws `OperationCanceledException`.

```csharp
try
{
    await client.VerifyAsync("jane@example.com");
}
catch (InsufficientCreditsException)
{
    // top up at https://mails.fit/pricing
}
catch (ApiException e)
{
    Console.Error.WriteLine($"{e.StatusCode} {e.Code}: {e.Message}");
}
```

Retries use exponential backoff with jitter (capped at 8 s) for 429 and 503, honoring
`Retry-After`; a `Retry-After` longer than 60 s is returned as `RateLimitException` instead of
blocking. `VerifyAsync`, `VerifyBatchAsync` and list creation send a random `Idempotency-Key` per
call, reused by that call's retries, so a retry never charges twice; set
`VerifyOptions.IdempotencyKey` to dedupe across processes.

## Configuration

```csharp
var client = new MailsFitClient(new MailsFitClientOptions
{
    ApiKey = "mf_live_...",                    // default: MAILSFIT_API_KEY
    BaseUrl = "https://api.mails.fit",         // https only, unless AllowInsecureHttp = true
    Timeout = TimeSpan.FromSeconds(30),        // per request
    MaxRetries = 2,                            // 429 and 503 (honouring Retry-After), failed GET requests
    PollInterval = TimeSpan.FromSeconds(2),    // VerifyAsync / WaitUntilDoneAsync polling
});
```

The API key is only sent in the `Authorization` header and never logged. List uploads are buffered
in memory (the API caps files at 50 MB).

## API coverage

| Area | Methods |
|---|---|
| Verify | `VerifyAsync`, `VerifyNoWaitAsync`, `VerifyBatchAsync` (up to 100), `GetVerificationAsync`, `GetCreditsAsync` |
| Lists | `Lists.CreateAsync`, `UploadAsync`, `ListAsync`, `GetAsync`, `WaitUntilDoneAsync`, `DownloadToAsync`, `GetMonitorAsync`, `SetMonitorAsync`, `DeleteMonitorAsync` |
| REST hooks | `Hooks.SubscribeAsync`, `UnsubscribeAsync`; `Webhooks.VerifyWebhookSignature` |
| Blacklist monitors | `Monitors.ListAsync`, `CreateAsync`, `GetAsync`, `DeleteAsync`, `VerifyAsync` |
| Enrich | `EnrichAsync(domain, email?)` |
| Placement tests | `PlacementTests.ListAsync`, `CreateAsync`, `GetAsync`, `MarkSentAsync` |
| Tools | `Tools.RunAsync`, `SpamTrapCheckerAsync`, `EmailFinderAsync`, `DomainSearchAsync`, `GetRunAsync` |
| Finder tasks | `FinderTasks.CreateAsync`, `GetAsync`, `WaitUntilDoneAsync` |

An example program is in [`examples/Quickstart`](https://github.com/mails-fit/mailsfit-dotnet/tree/main/examples/Quickstart).

## Use mails.fit from AI assistants (MCP)

mails.fit runs a hosted MCP server at `https://mcp.mails.fit/mcp`. Connect Claude, Cursor or any
other MCP client with your API key and the assistant can verify an address or a whole list, check a
domain's DNS and blacklist status, and find email addresses. Setup:
[mails.fit/docs/mcp](https://mails.fit/docs/mcp).

## Other SDKs

| Language | Package | Repository |
|---|---|---|
| Node.js | [`mailsfit`](https://www.npmjs.com/package/mailsfit) | [mails-fit/mailsfit-node](https://github.com/mails-fit/mailsfit-node) |
| Python | [`mailsfit`](https://pypi.org/project/mailsfit/) | [mails-fit/mailsfit-python](https://github.com/mails-fit/mailsfit-python) |
| Go | [`github.com/mails-fit/mailsfit-go`](https://pkg.go.dev/github.com/mails-fit/mailsfit-go) | [mails-fit/mailsfit-go](https://github.com/mails-fit/mailsfit-go) |
| Java | [`fit.mails:mailsfit`](https://central.sonatype.com/artifact/fit.mails/mailsfit) | [mails-fit/mailsfit-java](https://github.com/mails-fit/mailsfit-java) |
| .NET | [`MailsFit`](https://www.nuget.org/packages/MailsFit) | [mails-fit/mailsfit-dotnet](https://github.com/mails-fit/mailsfit-dotnet) |
| PHP | [`mailsfit/mailsfit`](https://packagist.org/packages/mailsfit/mailsfit) | [mails-fit/mailsfit-php](https://github.com/mails-fit/mailsfit-php) |
| Ruby | [`mailsfit`](https://rubygems.org/gems/mailsfit) | [mails-fit/mailsfit-ruby](https://github.com/mails-fit/mailsfit-ruby) |
| Rust | [`mailsfit`](https://crates.io/crates/mailsfit) | [mails-fit/mailsfit-rust](https://github.com/mails-fit/mailsfit-rust) |
| Swift | [`MailsFit`](https://swiftpackageindex.com/mails-fit/mailsfit-swift) | [mails-fit/mailsfit-swift](https://github.com/mails-fit/mailsfit-swift) |
| Dart | [`mailsfit`](https://pub.dev/packages/mailsfit) | [mails-fit/mailsfit-dart](https://github.com/mails-fit/mailsfit-dart) |

## Support

- Documentation: [mails.fit/docs](https://mails.fit/docs) · API reference: [mails.fit/docs/api](https://mails.fit/docs/api)
- Email: [support@mails.fit](mailto:support@mails.fit)
- Service status: [status.mails.fit](https://status.mails.fit)
- Bugs and feature requests: [GitHub issues](https://github.com/mails-fit/mailsfit-dotnet/issues)

## License

MIT © mails.fit. See [LICENSE](https://github.com/mails-fit/mailsfit-dotnet/blob/main/LICENSE).
