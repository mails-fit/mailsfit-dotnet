using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MailsFit;

/// <summary>
/// Checks webhook and REST hook deliveries. mails.fit sends <c>X-Mailsfit-Timestamp</c> (unix
/// seconds) and <c>X-Mailsfit-Signature: sha256=&lt;hex HMAC-SHA256 of "{timestamp}.{body}"&gt;</c>
/// keyed with your account's signing secret.
/// </summary>
public static class Webhooks
{
    /// <summary>Deliveries whose timestamp is further than this from now are refused by default, against replays.</summary>
    public static readonly TimeSpan DefaultTolerance = TimeSpan.FromMinutes(5);

    /// <summary>Verifies a delivery whose raw body is text (UTF-8).</summary>
    /// <param name="payload">Raw request body, exactly as received.</param>
    /// <param name="signature">Value of <c>X-Mailsfit-Signature</c>.</param>
    /// <param name="secret">Your signing secret.</param>
    /// <param name="timestamp">Value of <c>X-Mailsfit-Timestamp</c>.</param>
    /// <param name="tolerance">Accepted distance between the timestamp and now; defaults to 5 minutes.</param>
    /// <returns>True when the signature matches and the timestamp is within tolerance.</returns>
    public static bool VerifyWebhookSignature(string? payload, string? signature, string? secret, string? timestamp, TimeSpan? tolerance = null) =>
        payload != null && VerifyWebhookSignature(Encoding.UTF8.GetBytes(payload), signature, secret, timestamp, tolerance);

    /// <summary>Verifies a delivery from its raw body bytes.</summary>
    /// <param name="payload">Raw request body bytes, exactly as received.</param>
    /// <param name="signature">Value of <c>X-Mailsfit-Signature</c>.</param>
    /// <param name="secret">Your signing secret.</param>
    /// <param name="timestamp">Value of <c>X-Mailsfit-Timestamp</c>.</param>
    /// <param name="tolerance">Accepted distance between the timestamp and now; defaults to 5 minutes.</param>
    /// <returns>True when the signature matches and the timestamp is within tolerance.</returns>
    public static bool VerifyWebhookSignature(byte[]? payload, string? signature, string? secret, string? timestamp, TimeSpan? tolerance = null)
    {
        if (payload == null || signature == null || timestamp == null || string.IsNullOrEmpty(secret))
        {
            return false;
        }
        if (!long.TryParse(timestamp.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var ts))
        {
            return false;
        }
        var allowed = (tolerance ?? DefaultTolerance).TotalSeconds;
        if (Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ts) > allowed)
        {
            return false;
        }
        return FixedTimeEquals(Sign(payload, ts, secret!), signature.Trim());
    }

    /// <summary>Computes the signature header value for a payload, as mails.fit does.</summary>
    /// <returns><c>sha256=&lt;hex&gt;</c></returns>
    public static string Sign(byte[] payload, long timestamp, string secret)
    {
        if (payload == null)
        {
            throw new ArgumentNullException(nameof(payload));
        }
        if (secret == null)
        {
            throw new ArgumentNullException(nameof(secret));
        }
        var prefix = Encoding.ASCII.GetBytes(timestamp.ToString(CultureInfo.InvariantCulture) + ".");
        var message = new byte[prefix.Length + payload.Length];
        Buffer.BlockCopy(prefix, 0, message, 0, prefix.Length);
        Buffer.BlockCopy(payload, 0, message, prefix.Length, payload.Length);
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var digest = hmac.ComputeHash(message);
        var hex = new StringBuilder("sha256=", 7 + (digest.Length * 2));
        foreach (var b in digest)
        {
            hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }
        return hex.ToString();
    }

    /// <summary>Compares without an early exit, so timing does not reveal how much of a signature matched.</summary>
    private static bool FixedTimeEquals(string expected, string actual)
    {
        var diff = expected.Length ^ actual.Length;
        for (var i = 0; i < expected.Length; i++)
        {
            diff |= expected[i] ^ (i < actual.Length ? actual[i] : 0);
        }
        return diff == 0;
    }
}
