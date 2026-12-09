# mails.fit .NET SDK

Official .NET client for the [mails.fit](https://mails.fit) email verification API. Targets `net8.0` and `netstandard2.0`, async with `CancellationToken`, System.Text.Json, nullable annotations, SourceLink. Full API guides: https://mails.fit/docs

## Install

```bash
dotnet add package MailsFit
```

## Quickstart

```csharp
using MailsFit;

using var client = new MailsFitClient(); // reads MAILSFIT_API_KEY

// One address. Waits for the result, polling if the check takes longer than the server wait.
var result = await client.VerifyAsync("jane@example.com");
Console.WriteLine($"{result.Status} {result.Reason} {result.Score}");

// A list. Processing runs in the background; WaitUntilDoneAsync polls until done or failed.
var list = await client.Lists.CreateAsync(["jane@example.com", "joe@example.org"], "Leads");
var done = await client.Lists.WaitUntilDoneAsync(list.Id!);
await using var csv = File.Create("deliverable.csv");
await client.Lists.DownloadToAsync(done.Id!, csv, filter: "deliverable");
```

### Dependency injection

`MailsFitClient` works as a typed client with `IHttpClientFactory`:

```csharp
services.AddSingleton(new MailsFitClientOptions { ApiKey = configuration["MailsFit:ApiKey"] });
services.AddHttpClient<MailsFitClient>();
```

An injected `HttpClient` is never disposed by the SDK, and its `BaseAddress` and `Timeout` are not used: the SDK builds absolute URLs and applies `MailsFitClientOptions.Timeout` per request.

## Verifying webhook signatures

Deliveries (account webhooks and REST hooks) carry `X-Mailsfit-Timestamp` and `X-Mailsfit-Signature: sha256=<hex HMAC-SHA256 of "{timestamp}.{body}">`. Check them against the raw request body, before parsing it:

```csharp
// ASP.NET Core minimal API
app.MapPost("/webhooks/mailsfit", async (HttpRequest request) =>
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

## Error handling

All errors derive from `MailsFitException`. API error responses are `ApiException` subclasses carrying `StatusCode`, `Code`, `Message` and `RequestId`:

| Status | Exception |
|---|---|
| 401 | `AuthenticationException` |
| 402 | `InsufficientCreditsException` |
| 403 | `PermissionException` |
| 404 | `NotFoundException` |
| 400, 422 | `ValidationException` |
| 429 | `RateLimitException` (`RetryAfter`) |
| others | `ApiException` |

Request timeouts and polling helpers that give up (`VerifyAsync` on a pending check, `WaitUntilDoneAsync`) throw `MailsFitTimeoutException`; the work may still finish, so fetch it again by id later. Connection failures are `MailsFitException`. Cancelling your `CancellationToken` throws `OperationCanceledException`.

```csharp
try
{
    await client.VerifyAsync("jane@example.com");
}
catch (InsufficientCreditsException)
{
    // add credits
}
catch (ApiException e)
{
    Console.Error.WriteLine($"{e.StatusCode} {e.Code}: {e.Message}");
}
```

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

Retries use exponential backoff with jitter (capped at 8 s); a `Retry-After` longer than 60 s is returned as `RateLimitException` instead of blocking. `VerifyAsync`, `VerifyBatchAsync` and list creation send a random `Idempotency-Key` per call, reused by that call's retries, so a retry never charges twice; set `VerifyOptions.IdempotencyKey` to dedupe across processes. The API key is only sent in the `Authorization` header and never logged.

## API coverage

| Area | Methods |
|---|---|
| Verify | `VerifyAsync`, `VerifyNoWaitAsync`, `VerifyBatchAsync` (up to 100), `GetVerificationAsync`, `GetCreditsAsync` |
| Lists | `Lists.CreateAsync`, `UploadAsync` (CSV/XLSX; buffered in memory, the API caps files at 50 MB), `ListAsync`, `GetAsync`, `WaitUntilDoneAsync`, `DownloadToAsync`, `GetMonitorAsync`, `SetMonitorAsync`, `DeleteMonitorAsync` |
| REST hooks | `Hooks.SubscribeAsync`, `UnsubscribeAsync`; `Webhooks.VerifyWebhookSignature` |
| Blocklist monitors | `Monitors.ListAsync`, `CreateAsync`, `GetAsync`, `DeleteAsync`, `VerifyAsync` |
| Enrich | `EnrichAsync(domain, email?)` |
| Placement tests | `PlacementTests.ListAsync`, `CreateAsync`, `GetAsync`, `MarkSentAsync` |
| Tools | `Tools.RunAsync`, `SpamTrapCheckerAsync`, `EmailFinderAsync`, `DomainSearchAsync`, `GetRunAsync` |
| Finder tasks | `FinderTasks.CreateAsync`, `GetAsync`, `WaitUntilDoneAsync` |

An example program is in [`examples/Quickstart`](examples/Quickstart/Program.cs).

## License

MIT © mails.fit
