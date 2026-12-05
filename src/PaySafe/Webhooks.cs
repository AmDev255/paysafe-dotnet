using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PaySafe;

/// <summary>Webhook signature verification: HMAC-SHA256 over "timestamp.rawBody", constant-time comparison.</summary>
public static class Webhooks
{
    public const string SignatureHeader = "PaySafe-Signature";
    public const int DefaultToleranceSeconds = 300;
    private const int MaxHeaderBytes = 4096;
    private const int MaxPayloadBytes = 1024 * 1024;

    /// <summary>Builds a PaySafe-Signature value. Intended for tests.</summary>
    public static string Sign(string secret, ReadOnlySpan<byte> payload, long timestamp) => $"t={timestamp},v1={HmacHex(secret, timestamp, payload)}";

    /// <summary>True when the raw payload was signed by the secret within the tolerance window. Never throws.</summary>
    public static bool VerifySignature(string secret, ReadOnlySpan<byte> payload, string? header, int tolerance = DefaultToleranceSeconds, long? now = null) =>
        VerifySignature(new[] { secret }, payload, header, tolerance, now);

    public static bool VerifySignature(IReadOnlyList<string> secrets, ReadOnlySpan<byte> payload, string? header, int tolerance = DefaultToleranceSeconds, long? now = null)
    {
        try
        {
            Check(secrets, payload, header, tolerance, now);
            return true;
        }
        catch (SignatureVerificationException)
        {
            return false;
        }
    }

    /// <summary>Verifies the delivery and returns the typed event. Throws SignatureVerificationException with a reason.</summary>
    public static Event ConstructEvent(string secret, ReadOnlySpan<byte> payload, string? header, int tolerance = DefaultToleranceSeconds, long? now = null) =>
        ConstructEvent(new[] { secret }, payload, header, tolerance, now);

    public static Event ConstructEvent(IReadOnlyList<string> secrets, ReadOnlySpan<byte> payload, string? header, int tolerance = DefaultToleranceSeconds, long? now = null)
    {
        Check(secrets, payload, header, tolerance, now);
        Event? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<Event>(payload, PaySafeJson.Options);
        }
        catch (JsonException)
        {
            parsed = null;
        }

        if (parsed == null || parsed.Id.Length == 0 || parsed.Type.Length == 0)
        {
            throw new SignatureVerificationException(SignatureVerificationException.InvalidPayload, "Webhook payload is not an event object");
        }

        return parsed;
    }

    private static void Check(IReadOnlyList<string> secrets, ReadOnlySpan<byte> payload, string? header, int tolerance, long? now)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            throw new SignatureVerificationException(SignatureVerificationException.MissingHeader, "PaySafe-Signature header is missing");
        }

        if (header.Length > MaxHeaderBytes || payload.Length > MaxPayloadBytes)
        {
            throw new SignatureVerificationException(SignatureVerificationException.MalformedHeader, "Webhook header or payload is too large");
        }

        string? timestamp = null;
        var signatures = new List<string>();
        foreach (var part in header.Split(','))
        {
            var eq = part.IndexOf('=');
            if (eq < 0)
            {
                continue;
            }

            var key = part[..eq].Trim();
            var value = part[(eq + 1)..].Trim();
            if (key == "t")
            {
                timestamp = value;
            }
            else if (key == "v1")
            {
                signatures.Add(value.ToLowerInvariant());
            }
        }

        if (timestamp == null || timestamp.Length == 0 || !timestamp.All(char.IsAsciiDigit) || !long.TryParse(timestamp, out var t) || signatures.Count == 0)
        {
            throw new SignatureVerificationException(SignatureVerificationException.MalformedHeader, "PaySafe-Signature header is malformed");
        }

        var current = now ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (Math.Abs(current - t) > tolerance)
        {
            throw new SignatureVerificationException(SignatureVerificationException.TimestampOutsideTolerance, "Webhook timestamp is outside the tolerance window");
        }

        foreach (var secret in secrets)
        {
            var expected = Encoding.ASCII.GetBytes(HmacHex(secret, t, payload));
            foreach (var signature in signatures)
            {
                if (CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(signature)))
                {
                    return;
                }
            }
        }

        throw new SignatureVerificationException(SignatureVerificationException.SignatureMismatch, "Webhook signature does not match");
    }

    private static string HmacHex(string secret, long timestamp, ReadOnlySpan<byte> payload)
    {
        var prefix = Encoding.UTF8.GetBytes(timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
        var data = new byte[prefix.Length + payload.Length];
        prefix.CopyTo(data, 0);
        payload.CopyTo(data.AsSpan(prefix.Length));
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), data)).ToLowerInvariant();
    }
}
