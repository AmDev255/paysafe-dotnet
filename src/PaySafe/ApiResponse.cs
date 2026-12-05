using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace PaySafe;

/// <summary>The X-RateLimit-* headers of a response.</summary>
public sealed record RateLimit(long? Limit, long? Remaining, long? Reset)
{
    internal static RateLimit? FromHeaders(IReadOnlyDictionary<string, string> headers)
    {
        headers.TryGetValue("x-ratelimit-limit", out var limit);
        headers.TryGetValue("x-ratelimit-remaining", out var remaining);
        headers.TryGetValue("x-ratelimit-reset", out var reset);
        if (limit == null && remaining == null && reset == null)
        {
            return null;
        }

        return new RateLimit(ParseLong(limit), ParseLong(remaining), ParseLong(reset));
    }

    private static long? ParseLong(string? s) =>
        s != null && long.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
}

/// <summary>The raw outcome of a request. Every model carries the one it came from in LastResponse.</summary>
public sealed class ApiResponse
{
    public ApiResponse(int status, IReadOnlyDictionary<string, string> headers, byte[] body, string? idempotencyKey)
    {
        Status = status;
        Headers = headers;
        Body = body;
        IdempotencyKey = idempotencyKey;
    }

    public int Status { get; }

    /// <summary>Lower-cased header names.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; }

    public byte[] Body { get; }

    /// <summary>The Idempotency-Key that was sent, including generated ones.</summary>
    public string? IdempotencyKey { get; }

    public string? RequestId => Header("x-request-id");

    public RateLimit? RateLimit => RateLimit.FromHeaders(Headers);

    public bool IdempotentReplayed => Header("idempotent-replayed") == "true";

    /// <summary>Seconds from Retry-After, or null when absent.</summary>
    public int? RetryAfter
    {
        get
        {
            var value = Header("retry-after")?.Trim();
            if (value == null)
            {
                return null;
            }

            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
            {
                return seconds;
            }

            if (DateTimeOffset.TryParseExact(value, "r", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
            {
                return (int)Math.Max(0, Math.Ceiling((at - DateTimeOffset.UtcNow).TotalSeconds));
            }

            return null;
        }
    }

    public string BodyAsString() => Encoding.UTF8.GetString(Body);

    internal JsonObject? JsonObject() => Body.Length == 0 ? null : PaySafeJson.ParseObjectOrNull(Body);

    private string? Header(string name) => Headers.TryGetValue(name, out var v) ? v : null;
}
