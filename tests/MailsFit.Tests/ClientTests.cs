using System.Text;
using Microsoft.Extensions.DependencyInjection;

namespace MailsFit.Tests;

public class ClientTests
{
    private const string Pending = "{\"id\":7,\"state\":\"pending\",\"email\":\"jane@example.com\"}";
    private const string Done = "{\"id\":7,\"state\":\"done\",\"email\":\"jane@example.com\",\"status\":\"deliverable\","
        + "\"reason\":\"accepted\",\"score\":95,\"catch_all\":false,\"mx_found\":true,\"smtp_code\":250,\"future_field\":{\"x\":1}}";

    private readonly MockHandler _mock = new();
    private readonly MailsFitClient _client;

    public ClientTests() => _client = _mock.Client();

    [Fact]
    public async Task VerifyPollsPendingResultAndSendsAuth()
    {
        _mock.On("POST", "/v1/verify", 202, Pending).On("GET", "/v1/verify/7", 202, Pending).On("GET", "/v1/verify/7", 200, Done);
        var v = await _client.VerifyAsync("jane@example.com", new VerifyOptions { IdempotencyKey = "k1" });
        Assert.True(v.IsDone);
        Assert.Equal("deliverable", v.Status);
        Assert.Equal(95, v.Score);
        Assert.False(v.CatchAll);
        Assert.Equal(250, v.SmtpCode);
        Assert.Equal(3, _mock.Requests.Count);
        var first = _mock.Requests[0];
        Assert.Equal("Bearer mf_live_test", first.Header("Authorization"));
        Assert.Equal("mailsfit-dotnet/" + MailsFitClient.Version, first.Header("User-Agent"));
        Assert.Equal("k1", first.Header("Idempotency-Key"));
        Assert.Equal("{\"email\":\"jane@example.com\"}", first.BodyText);
    }

    [Fact]
    public async Task VerifyTimesOutWhenStillPending()
    {
        _mock.On("POST", "/v1/verify", 202, Pending).On("GET", "/v1/verify/7", 202, Pending);
        var e = await Assert.ThrowsAsync<MailsFitTimeoutException>(() =>
            _client.VerifyAsync("jane@example.com", new VerifyOptions { Timeout = TimeSpan.FromMilliseconds(50) }));
        Assert.Contains("verification 7", e.Message);
    }

    [Fact]
    public async Task VerifyNoWaitReturnsPendingWithoutPolling()
    {
        _mock.On("POST", "/v1/verify", 202, Pending);
        var v = await _client.VerifyNoWaitAsync("jane@example.com");
        Assert.True(v.IsPending);
        Assert.Single(_mock.Requests);
        Assert.Equal("{\"email\":\"jane@example.com\",\"wait\":0}", _mock.Last.BodyText);
    }

    [Fact]
    public async Task ChargingCallsSendOneGeneratedIdempotencyKeyAcrossRetries()
    {
        _mock.On("POST", "/v1/verify", 503, "{\"error\":{\"code\":\"busy\",\"message\":\"busy\"}}", "Retry-After", "0")
            .On("POST", "/v1/verify", 200, Done)
            .On("POST", "/v1/verify/batch", 200, "{\"results\":[],\"pending\":0}")
            .On("POST", "/v1/lists", 202, "{\"id\":\"abc12345\",\"status\":\"ingesting\"}");
        await _client.VerifyAsync("jane@example.com");
        var k1 = _mock.Requests[0].Header("Idempotency-Key");
        Assert.True(Guid.TryParse(k1, out _));
        Assert.Equal(k1, _mock.Requests[1].Header("Idempotency-Key"));

        await _client.VerifyAsync("jane@example.com");
        Assert.NotEqual(k1, _mock.Last.Header("Idempotency-Key"));

        await _client.VerifyBatchAsync(["a@b.co"]);
        Assert.True(Guid.TryParse(_mock.Last.Header("Idempotency-Key"), out _));
        await _client.Lists.CreateAsync(["a@b.co"]);
        Assert.True(Guid.TryParse(_mock.Last.Header("Idempotency-Key"), out _));
        await _client.Lists.UploadAsync(new MemoryStream("a"u8.ToArray()), "a.csv");
        Assert.True(Guid.TryParse(_mock.Last.Header("Idempotency-Key"), out _));
    }

    [Fact]
    public async Task VerifyBatchDecodesErrorItems()
    {
        _mock.On("POST", "/v1/verify/batch", 200, "{\"results\":[" + Done
            + ",{\"email\":\"bad\",\"error\":{\"code\":\"invalid_request\",\"message\":\"Not an address\"}}],\"pending\":0}");
        var b = await _client.VerifyBatchAsync(["jane@example.com", "bad"], new VerifyOptions { WaitSeconds = 5 });
        Assert.Equal(2, b.Results!.Count);
        Assert.False(b.Results[0].IsError);
        Assert.True(b.Results[1].IsError);
        Assert.Equal("invalid_request", b.Results[1].Error!.Code);
        Assert.Equal("{\"emails\":[\"jane@example.com\",\"bad\"],\"wait\":5}", _mock.Last.BodyText);
        await Assert.ThrowsAsync<ArgumentException>(() => _client.VerifyBatchAsync([]));
    }

    [Theory]
    [InlineData(400, typeof(ValidationException))]
    [InlineData(401, typeof(AuthenticationException))]
    [InlineData(402, typeof(InsufficientCreditsException))]
    [InlineData(403, typeof(PermissionException))]
    [InlineData(404, typeof(NotFoundException))]
    [InlineData(422, typeof(ValidationException))]
    [InlineData(409, typeof(ApiException))]
    public async Task ErrorStatusesMapToTypedExceptions(int status, Type expected)
    {
        _mock.On("GET", "/v1/lists/x", status, "{\"error\":{\"code\":\"c\",\"message\":\"m\"}}", "X-Request-Id", "req-1");
        var e = await Assert.ThrowsAnyAsync<ApiException>(() => _client.Lists.GetAsync("x"));
        Assert.Equal(expected, e.GetType());
        Assert.Equal(status, e.StatusCode);
        Assert.Equal("c", e.Code);
        Assert.Equal("m", e.Message);
        Assert.Equal("req-1", e.RequestId);
    }

    [Fact]
    public async Task ToolErrorBodyWithPlainMessage()
    {
        _mock.On("GET", "/v1/tools/mx-lookup", 422, "{\"error\":\"Enter a domain\"}");
        var e = await Assert.ThrowsAsync<ValidationException>(() =>
            _client.Tools.RunAsync("mx-lookup", new Dictionary<string, string?> { ["q"] = "" }));
        Assert.Null(e.Code);
        Assert.Equal("Enter a domain", e.Message);
    }

    [Fact]
    public async Task Retries429HonoringRetryAfterThenSucceeds()
    {
        _mock.On("GET", "/v1/credits", 429, "{\"error\":{\"code\":\"rate_limited\",\"message\":\"slow\"}}", "Retry-After", "0")
            .On("GET", "/v1/credits", 200, "{\"balance\":42}");
        Assert.Equal(42, (await _client.GetCreditsAsync()).Balance);
        Assert.Equal(2, _mock.Requests.Count);
    }

    [Fact]
    public async Task RateLimitSurfacesAfterRetriesRunOut()
    {
        _mock.On("POST", "/v1/verify", 429, "{\"error\":{\"code\":\"rate_limited\",\"message\":\"slow\"}}", "Retry-After", "0");
        var e = await Assert.ThrowsAsync<RateLimitException>(() => _client.VerifyAsync("a@b.co"));
        Assert.Equal(TimeSpan.Zero, e.RetryAfter);
        Assert.Equal(3, _mock.Requests.Count);
    }

    [Fact]
    public async Task LongRetryAfterIsNotWaitedFor()
    {
        _mock.On("GET", "/v1/credits", 429, "{\"error\":\"slow\",\"retry_after\":3600}");
        var e = await Assert.ThrowsAsync<RateLimitException>(() => _client.GetCreditsAsync());
        Assert.Equal(TimeSpan.FromHours(1), e.RetryAfter);
        Assert.Single(_mock.Requests);
    }

    [Fact]
    public async Task Retries503ButNot500()
    {
        _mock.On("POST", "/v1/placement-tests", 503, "{\"error\":{\"code\":\"busy\",\"message\":\"busy\"}}", "Retry-After", "0")
            .On("POST", "/v1/placement-tests", 201, "{\"id\":3,\"token\":\"t\",\"status\":\"waiting\",\"seeds\":[{\"address\":\"s@x.io\"}]}");
        var t = await _client.PlacementTests.CreateAsync();
        Assert.Equal("t", t.Token);
        Assert.Equal("s@x.io", t.Seeds![0].Address);

        _mock.On("POST", "/v1/enrich", 500, "{\"error\":{\"code\":\"internal\",\"message\":\"boom\"}}");
        var before = _mock.Requests.Count;
        await Assert.ThrowsAsync<ApiException>(() => _client.EnrichAsync("example.com"));
        Assert.Equal(before + 1, _mock.Requests.Count);
    }

    [Fact]
    public async Task ConnectionFailuresRetryOnGetOnly()
    {
        _mock.Fail("GET", "/v1/credits").On("GET", "/v1/credits", 200, "{\"balance\":1}");
        Assert.Equal(1, (await _client.GetCreditsAsync()).Balance);

        _mock.Fail("POST", "/v1/monitors");
        var before = _mock.Requests.Count;
        var e = await Assert.ThrowsAsync<MailsFitException>(() => _client.Monitors.CreateAsync("1.2.3.4"));
        Assert.IsType<HttpRequestException>(e.InnerException);
        Assert.Equal(before + 1, _mock.Requests.Count);
    }

    [Fact]
    public async Task CancellationPropagates()
    {
        _mock.On("POST", "/v1/verify", 202, Pending).On("GET", "/v1/verify/7", 202, Pending);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _client.VerifyAsync("a@b.co", cancellationToken: cts.Token));
    }

    [Fact]
    public void RefusesPlainHttpUnlessAllowed()
    {
        Assert.Throws<ArgumentException>(() => new MailsFitClient(new MailsFitClientOptions { ApiKey = "k", BaseUrl = "http://api.mails.fit" }));
        Assert.Throws<ArgumentException>(() => new MailsFitClient(new MailsFitClientOptions { ApiKey = "k", BaseUrl = "not a url" }));
    }

    [Fact]
    public async Task ListsCreateWaitDownloadAndMonitor()
    {
        const string processing = "{\"id\":\"k3v9q2mx\",\"status\":\"processing\",\"progress\":{\"pending\":2}}";
        const string done = "{\"id\":\"k3v9q2mx\",\"status\":\"done\",\"rows\":2,\"progress\":{\"deliverable\":2},\"eta_seconds\":null}";
        _mock.On("POST", "/v1/lists", 202, processing)
            .On("GET", "/v1/lists/k3v9q2mx", 200, processing).On("GET", "/v1/lists/k3v9q2mx", 200, done)
            .On("GET", "/v1/lists", 200, "{\"lists\":[{\"id\":\"k3v9q2mx\",\"name\":\"Leads\",\"status\":\"done\"}]}")
            .On("GET", "/v1/lists/k3v9q2mx/download", 200, "email,mf_status\na@b.co,deliverable\n")
            .On("PUT", "/v1/lists/k3v9q2mx/monitor", 200, "{\"monitor\":{\"interval_days\":7}}")
            .On("DELETE", "/v1/lists/k3v9q2mx/monitor", 204, null);

        var created = await _client.Lists.CreateAsync(["a@b.co", "c@d.co"], "Leads");
        Assert.Equal("{\"emails\":[\"a@b.co\",\"c@d.co\"],\"name\":\"Leads\"}", _mock.Last.BodyText);
        Assert.Equal(2, created.Progress!.Pending);

        var finished = await _client.Lists.WaitUntilDoneAsync("k3v9q2mx");
        Assert.True(finished.IsFinished);
        Assert.Equal(2, finished.Progress!.Deliverable);

        Assert.Equal("Leads", (await _client.Lists.ListAsync())[0].Name);

        using var csv = new MemoryStream();
        await _client.Lists.DownloadToAsync("k3v9q2mx", csv, "deliverable,risky");
        Assert.Equal("email,mf_status\na@b.co,deliverable\n", Encoding.UTF8.GetString(csv.ToArray()));
        Assert.Equal("?filter=deliverable%2Crisky", _mock.Last.Uri.Query);

        var monitor = await _client.Lists.SetMonitorAsync("k3v9q2mx", 7);
        Assert.Equal(7, monitor.Monitor!.Value.GetProperty("interval_days").GetInt32());
        Assert.Equal("{\"interval_days\":7}", _mock.Last.BodyText);
        await _client.Lists.DeleteMonitorAsync("k3v9q2mx");
        Assert.Equal(HttpMethod.Delete, _mock.Last.Method);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _client.Lists.SetMonitorAsync("k3v9q2mx", 14));
    }

    [Fact]
    public async Task DownloadErrorIsMapped()
    {
        _mock.On("GET", "/v1/lists/k3v9q2mx/download", 409, "{\"error\":{\"code\":\"not_finished\",\"message\":\"Still processing\"}}");
        var e = await Assert.ThrowsAsync<ApiException>(() => _client.Lists.DownloadToAsync("k3v9q2mx", Stream.Null));
        Assert.Equal(409, e.StatusCode);
        Assert.Equal("not_finished", e.Code);
    }

    [Fact]
    public async Task ListUploadSendsMultipart()
    {
        _mock.On("POST", "/v1/lists", 202, "{\"id\":\"abc12345\",\"status\":\"ingesting\"}");
        var list = await _client.Lists.UploadAsync(new MemoryStream("email\na@b.co\n"u8.ToArray()), "leads.csv",
            new ListUploadOptions { Name = "Q4", EmailColumn = "email" });
        Assert.Equal("abc12345", list.Id);
        Assert.StartsWith("multipart/form-data", _mock.Last.ContentType);
        var body = _mock.Last.BodyText;
        Assert.Contains("name=name", body);
        Assert.Contains("Q4", body);
        Assert.Contains("name=email_column", body);
        Assert.Contains("filename=leads.csv", body);
        Assert.Contains("email\na@b.co\n", body);
        Assert.DoesNotContain("webhook_url", body);
    }

    [Fact]
    public async Task HooksSubscribeAndUnsubscribe()
    {
        _mock.On("POST", "/v1/hooks", 201, "{\"id\":9,\"event\":\"list.completed\",\"target_url\":\"https://hooks.example.com/x\"}")
            .On("DELETE", "/v1/hooks/9", 204, null);
        var h = await _client.Hooks.SubscribeAsync("https://hooks.example.com/x", HookEvent.ListCompleted);
        Assert.Equal("https://hooks.example.com/x", h.TargetUrl);
        Assert.Equal("{\"target_url\":\"https://hooks.example.com/x\",\"event\":\"list.completed\"}", _mock.Last.BodyText);
        await _client.Hooks.UnsubscribeAsync(9);
        Assert.Equal(HttpMethod.Delete, _mock.Last.Method);
    }

    [Fact]
    public async Task MonitorsCrud()
    {
        const string m = "{\"id\":5,\"kind\":\"domain\",\"target\":\"example.com\",\"verified\":false,\"verify_record\":\"mailsfit-verify=abc\","
            + "\"listed\":[{\"zone\":\"dbl.example\",\"subject\":\"example.com\",\"delist\":null}]}";
        _mock.On("GET", "/v1/monitors", 200, "{\"data\":[" + m + "],\"limit\":3,\"interval_hours\":6}")
            .On("POST", "/v1/monitors", 201, m)
            .On("GET", "/v1/monitors/5", 200, "{\"monitor\":" + m + ",\"checks\":[{\"checked_at\":\"t\",\"listed\":[\"dbl.example\"],\"unanswered\":1}]}")
            .On("POST", "/v1/monitors/5/verify", 200, m.Replace("\"verified\":false", "\"verified\":true"))
            .On("DELETE", "/v1/monitors/5", 204, null);
        Assert.Equal(6, (await _client.Monitors.ListAsync()).IntervalHours);
        Assert.Equal("mailsfit-verify=abc", (await _client.Monitors.CreateAsync("example.com")).VerifyRecord);
        var d = await _client.Monitors.GetAsync(5);
        Assert.Equal("dbl.example", d.Monitor!.Listed![0].Zone);
        Assert.Equal(1, d.Checks![0].Unanswered);
        Assert.True((await _client.Monitors.VerifyAsync(5)).Verified);
        await _client.Monitors.DeleteAsync(5);
    }

    [Fact]
    public async Task PlacementTestsListGetMarkSent()
    {
        _mock.On("GET", "/v1/placement-tests", 200, "{\"data\":[{\"id\":3,\"status\":\"waiting\"}]}")
            .On("GET", "/v1/placement-tests/3", 200, "{\"id\":3,\"status\":\"done\",\"score\":75}")
            .On("POST", "/v1/placement-tests/3/sent", 200, "{\"id\":3,\"status\":\"waiting\",\"sent_at\":\"now\"}");
        Assert.Single(await _client.PlacementTests.ListAsync());
        Assert.Equal(75, (await _client.PlacementTests.GetAsync(3)).Score);
        Assert.Equal("now", (await _client.PlacementTests.MarkSentAsync(3)).SentAt);
    }

    [Fact]
    public async Task EnrichDecodesNestedObjects()
    {
        _mock.On("POST", "/v1/enrich", 200, "{\"domain\":\"example.com\",\"company\":{\"name\":\"Example\",\"socials\":[[\"x\",\"https://x.com/e\"]]},"
            + "\"mail\":{\"spf\":\"ok\",\"mx_hosts\":[\"mx.example.com\"]},\"gravatar\":{\"exists\":null},\"charged\":true}");
        var e = await _client.EnrichAsync("example.com", "jane@example.com");
        Assert.Equal("Example", e.Company!.Name);
        Assert.Equal("https://x.com/e", e.Company.Socials![0][1]);
        Assert.Equal("mx.example.com", e.Mail!.MxHosts![0]);
        Assert.Null(e.Gravatar!.Exists);
        Assert.Equal("{\"domain\":\"example.com\",\"email\":\"jane@example.com\"}", _mock.Last.BodyText);
    }

    [Fact]
    public async Task ToolsRunSpamTrapFinderAndRuns()
    {
        _mock.On("GET", "/v1/tools/dkim-checker", 200, "{\"tool\":\"dkim-checker\",\"result\":{\"found\":true}}")
            .On("GET", "/v1/tools/spam-trap-checker", 200,
                "{\"tool\":\"spam-trap-checker\",\"result\":{\"risk\":\"low\",\"signals\":[{\"code\":\"new_domain\",\"risk\":\"low\"}],\"registered_days\":40}}")
            .On("POST", "/v1/tools/email-finder", 202, "{\"id\":12,\"status_url\":\"/v1/tools/runs/12\"}")
            .On("POST", "/v1/tools/domain-search", 202, "{\"id\":13,\"status_url\":\"/v1/tools/runs/13\"}")
            .On("GET", "/v1/tools/runs/12", 200, "{\"id\":12,\"results\":[]}");
        var run = await _client.Tools.RunAsync("dkim-checker", new Dictionary<string, string?> { ["q"] = "example.com", ["selector"] = null });
        Assert.True(run.Result!.Value.GetProperty("found").GetBoolean());
        Assert.Equal("?q=example.com", _mock.Last.Uri.Query);

        var s = await _client.Tools.SpamTrapCheckerAsync("a b@example.com");
        Assert.Equal("low", s.Risk);
        Assert.Equal(40, s.RegisteredDays);
        Assert.Equal("?q=a%20b%40example.com", _mock.Last.Uri.Query);

        var q = await _client.Tools.EmailFinderAsync("Jane", "Doe", "Example Inc");
        Assert.Equal("/v1/tools/runs/12", q.StatusUrl);
        Assert.Equal("{\"first_name\":\"Jane\",\"last_name\":\"Doe\",\"domain\":\"Example Inc\"}", _mock.Last.BodyText);
        Assert.Equal(13, (await _client.Tools.DomainSearchAsync("example.com")).Id);
        Assert.Equal(System.Text.Json.JsonValueKind.Array, (await _client.Tools.GetRunAsync(12)).GetProperty("results").ValueKind);
    }

    [Fact]
    public async Task FinderTasksCreateAndWait()
    {
        _mock.On("POST", "/v1/finder/tasks", 202, "{\"id\":42,\"status_url\":\"/v1/finder/tasks/42\"}")
            .On("GET", "/v1/finder/tasks/42", 200, "{\"id\":42,\"status\":\"running\",\"results\":[]}")
            .On("GET", "/v1/finder/tasks/42", 200,
                "{\"id\":42,\"status\":\"done\",\"domain\":\"example.com\",\"results\":[{\"email\":\"jane@example.com\",\"score\":90,\"source\":\"pattern\"}]}");
        var q = await _client.FinderTasks.CreateAsync(new FinderTaskRequest { FirstName = "Jane", LastName = "Doe", Company = "Example", Title = "CTO" });
        Assert.Equal(42, q.Id);
        Assert.Equal("{\"first_name\":\"Jane\",\"last_name\":\"Doe\",\"company\":\"Example\",\"title\":\"CTO\"}", _mock.Last.BodyText);
        var t = await _client.FinderTasks.WaitUntilDoneAsync(42);
        Assert.Equal("jane@example.com", t.Results![0].Email);
        await Assert.ThrowsAsync<ArgumentException>(() => _client.FinderTasks.CreateAsync(new FinderTaskRequest { FirstName = "A", LastName = "B" }));
    }

    [Fact]
    public async Task WaitUntilDoneThrowsTimeout()
    {
        _mock.On("GET", "/v1/finder/tasks/1", 200, "{\"id\":1,\"status\":\"queued\",\"results\":[]}");
        await Assert.ThrowsAsync<MailsFitTimeoutException>(() => _client.FinderTasks.WaitUntilDoneAsync(1, TimeSpan.FromMilliseconds(30)));
    }

    [Fact]
    public async Task KeylessClientSendsNoAuthorization()
    {
        _mock.On("GET", "/v1/tools/mx-lookup", 200, "{\"tool\":\"mx-lookup\",\"result\":{}}");
        using var anon = new MailsFitClient(new HttpClient(_mock), new MailsFitClientOptions { ApiKey = " ", BaseUrl = "http://mock.local", AllowInsecureHttp = true });
        await anon.Tools.RunAsync("mx-lookup", new Dictionary<string, string?> { ["q"] = "example.com" });
        Assert.Null(_mock.Last.Header("Authorization"));
    }

    [Fact]
    public async Task WorksAsTypedClientFromHttpClientFactory()
    {
        _mock.On("GET", "/v1/credits", 200, "{\"balance\":5}");
        var services = new ServiceCollection();
        services.AddSingleton(new MailsFitClientOptions { ApiKey = "mf_live_di", BaseUrl = "http://mock.local", AllowInsecureHttp = true });
        services.AddHttpClient<MailsFitClient>().ConfigurePrimaryHttpMessageHandler(() => _mock);
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<MailsFitClient>();
        Assert.Equal(5, (await client.GetCreditsAsync()).Balance);
        Assert.Equal("Bearer mf_live_di", _mock.Last.Header("Authorization"));
    }
}
