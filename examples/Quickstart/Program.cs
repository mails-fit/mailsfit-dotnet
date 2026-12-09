// Run with a real key: MAILSFIT_API_KEY=mf_live_... dotnet run --project examples/Quickstart -- jane@example.com
using System.Text;
using MailsFit;

var email = args.Length > 0 ? args[0] : "jane@example.com";
using var client = new MailsFitClient();

try
{
    Console.WriteLine($"Credits: {(await client.GetCreditsAsync()).Balance}");

    var result = await client.VerifyAsync(email);
    Console.WriteLine($"{result.Email}: {result.Status} ({result.Reason}, score {result.Score})");

    var list = await client.Lists.CreateAsync([email], "SDK quickstart");
    var done = await client.Lists.WaitUntilDoneAsync(list.Id!);
    Console.WriteLine($"List {done.Id} {done.Status}");

    const string body = "{\"event\":\"list.completed\"}";
    var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    var signature = Webhooks.Sign(Encoding.UTF8.GetBytes(body), ts, "secret");
    Console.WriteLine($"Webhook signature valid: {Webhooks.VerifyWebhookSignature(body, signature, "secret", ts.ToString())}");
}
catch (ApiException e)
{
    Console.Error.WriteLine($"API error {e.StatusCode} {e.Code}: {e.Message}");
    return 1;
}
return 0;
