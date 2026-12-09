using System.Text;

namespace MailsFit.Tests;

public class WebhooksTests
{
    private const string Body = "{\"event\":\"list.completed\",\"list_id\":\"k3v9q2mx\"}";
    private const string Secret = "whsec_test_secret";

    // Independently computed: HMAC-SHA256("whsec_test_secret", "1700000000." + Body).
    private const string Vector = "sha256=4467ffd76cfc55c6c95a14385ffe748d754ecf66bd526a620ab6815e5ffaf2e6";

    [Fact]
    public void SignMatchesServerVectors()
    {
        Assert.Equal(Vector, Webhooks.Sign(Encoding.UTF8.GetBytes(Body), 1700000000, Secret));
        // Same reference as the server's own test: key "Jefe", payload "0." + RFC 4231 case 2 data.
        Assert.Equal("sha256=37f471929915ccd2cbbe79feb84ffcff4f2bb25e15fc41c2506687331ae179cc",
            Webhooks.Sign(Encoding.UTF8.GetBytes("what do ya want for nothing?"), 0, "Jefe"));
    }

    [Fact]
    public void VerifiesVectorWithinTolerance()
    {
        var age = TimeSpan.FromSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1700000000 + 60);
        Assert.True(Webhooks.VerifyWebhookSignature(Body, Vector, Secret, "1700000000", age));
        Assert.False(Webhooks.VerifyWebhookSignature(Body, Vector, Secret, "1700000000"), "stale for the default tolerance");
    }

    [Fact]
    public void RejectsTamperingAndBadInput()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sig = Webhooks.Sign(Encoding.UTF8.GetBytes(Body), now, Secret);
        var ts = now.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(Webhooks.VerifyWebhookSignature(Body, sig, Secret, ts));
        Assert.False(Webhooks.VerifyWebhookSignature(Body + " ", sig, Secret, ts));
        Assert.False(Webhooks.VerifyWebhookSignature(Body, sig, "other", ts));
        Assert.False(Webhooks.VerifyWebhookSignature(Body, sig[..^1], Secret, ts));
        Assert.False(Webhooks.VerifyWebhookSignature(Body, sig, Secret, "abc"));
        Assert.False(Webhooks.VerifyWebhookSignature(Body, null, Secret, ts));
    }
}
