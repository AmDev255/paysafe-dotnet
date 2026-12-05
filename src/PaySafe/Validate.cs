using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PaySafe;

internal static partial class Validate
{
    public const int MaxBodyBytes = 65536;
    public const int MaxMetadataBytes = 8192;

    private static readonly HashSet<string> ProtectedHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "authorization", "host", "content-length", "transfer-encoding", "connection",
    };

    private static readonly HashSet<string> Loopback = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost", "127.0.0.1", "::1", "[::1]", "host.docker.internal",
    };

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,64}\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9-]{1,100}\z")]
    private static partial Regex HeaderNamePattern();

    [GeneratedRegex(@"^[A-Za-z0-9._-]{8,64}\z")]
    private static partial Regex RequestIdPattern();

    [GeneratedRegex(@"^\+255[0-9]{9}\z")]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"^[A-Za-z0-9_]{1,40}\z")]
    private static partial Regex QueryKeyPattern();

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}(T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]+)?(Z|[+-][0-9]{2}:[0-9]{2}))?\z")]
    private static partial Regex DateTimePattern();

    [GeneratedRegex(@"^[A-Za-z0-9_]+\z")]
    private static partial Regex ApiKeyPattern();

    public static bool HasControl(string s, bool allowTab)
    {
        foreach (var c in s)
        {
            if (c == '\u007F' || (c < ' ' && !(allowTab && c == '\t')))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsApiKeyShape(string key) => ApiKeyPattern().IsMatch(key);

    public static void IdempotencyKey(string key)
    {
        if (key.Length is < 1 or > 255 || key.Any(c => c < ' ' || c > '~'))
        {
            throw new InvalidRequestException("Idempotency-Key must be 1 to 255 printable ASCII characters");
        }
    }

    public static void RequestId(string value)
    {
        if (!RequestIdPattern().IsMatch(value))
        {
            throw new InvalidRequestException("X-Request-ID must be 8 to 64 characters of A-Z a-z 0-9 . _ -");
        }
    }

    /// <summary>Identifiers go into URL paths; anything outside the id alphabet is rejected.</summary>
    public static string Id(string? value, string name = "id")
    {
        if (value == null || !IdPattern().IsMatch(value))
        {
            throw new InvalidRequestException($"{name} must be 1 to 64 characters of A-Z a-z 0-9 _ -", name);
        }

        return value;
    }

    public static void Headers(IReadOnlyDictionary<string, string> headers)
    {
        foreach (var (name, value) in headers)
        {
            if (!HeaderNamePattern().IsMatch(name))
            {
                throw new InvalidRequestException("Header names may only contain letters, digits and dashes");
            }

            if (ProtectedHeaders.Contains(name))
            {
                throw new InvalidRequestException($"The {name} header cannot be overridden");
            }

            if (value == null || value.Length > 4096 || HasControl(value, true))
            {
                throw new InvalidRequestException($"Header {name} has an invalid value");
            }
        }
    }

    public static void Required(string? value, string field)
    {
        if (string.IsNullOrEmpty(value))
        {
            throw new InvalidRequestException($"{field} is required", field);
        }
    }

    public static void Phone(string? value, string field)
    {
        if (value == null || !PhonePattern().IsMatch(value))
        {
            throw new InvalidRequestException($"{field} must be an E.164 Tanzanian number (+255 followed by nine digits)", field);
        }
    }

    public static void Amount(long value, long min, long max, string field)
    {
        if (value < min || value > max)
        {
            throw new InvalidRequestException($"{field} must be an integer between {min} and {max}", field);
        }
    }

    public static void OptionalAmount(long? value, long min, long max, string field)
    {
        if (value != null)
        {
            Amount(value.Value, min, max, field);
        }
    }

    public static void Enum(string? value, string field, IReadOnlyList<string> allowed)
    {
        if (value != null && !allowed.Contains(value))
        {
            throw new InvalidRequestException($"{field} must be one of {string.Join(", ", allowed)}", field);
        }
    }

    public static void String(string? value, string field, int min, int max)
    {
        if (value == null)
        {
            return;
        }

        var n = value.EnumerateRunes().Count();
        if (n < min || n > max || HasControl(value, true))
        {
            throw new InvalidRequestException($"{field} must be a string of {min} to {max} characters", field);
        }
    }

    public static void Metadata(JsonObject? value, string field = "metadata")
    {
        if (value == null)
        {
            return;
        }

        if (Encoding.UTF8.GetByteCount(value.ToJsonString()) > MaxMetadataBytes)
        {
            throw new InvalidRequestException($"{field} must encode to at most {MaxMetadataBytes} bytes of JSON", field);
        }
    }

    public static bool IsLoopback(string? host) => host != null && Loopback.Contains(host);

    public static void Url(string? value, string field, int maxLength)
    {
        if (value == null)
        {
            return;
        }

        if (value.Length > maxLength || value.Any(char.IsWhiteSpace) || HasControl(value, false))
        {
            throw new InvalidRequestException($"{field} must be a URL of at most {maxLength} characters", field);
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            throw new InvalidRequestException($"{field} must be an absolute URL", field);
        }

        if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && IsLoopback(uri.Host)))
        {
            throw new InvalidRequestException($"{field} must use https", field);
        }
    }

    public static void Limit(int? limit)
    {
        if (limit is < 1 or > 100)
        {
            throw new InvalidRequestException("limit must be an integer between 1 and 100", "limit");
        }
    }

    public static void Cursor(string? cursor)
    {
        if (cursor == null)
        {
            return;
        }

        if (cursor.Length is 0 or > 200 || cursor.Any(c => c < '!' || c > '~'))
        {
            throw new InvalidRequestException("cursor must be an opaque value returned by a previous list call", "cursor");
        }
    }

    public static void QueryValue(string key, string value)
    {
        if (!QueryKeyPattern().IsMatch(key))
        {
            throw new InvalidRequestException("Query parameter names must be alphanumeric");
        }

        if (value.Length > 500 || HasControl(value, false))
        {
            throw new InvalidRequestException($"{key} has an invalid value", key);
        }
    }

    public static void BodySize(byte[] body)
    {
        if (body.Length > MaxBodyBytes)
        {
            throw new InvalidRequestException($"Request body exceeds the {MaxBodyBytes} byte limit");
        }
    }

    public static void DateString(string? value, string field)
    {
        if (value != null && !DateTimePattern().IsMatch(value))
        {
            throw new InvalidRequestException($"{field} must be an RFC 3339 timestamp or a YYYY-MM-DD date", field);
        }
    }

    public static void EncodedBody<T>(T value)
    {
        BodySize(JsonSerializer.SerializeToUtf8Bytes(value, PaySafeJson.Options));
    }
}
