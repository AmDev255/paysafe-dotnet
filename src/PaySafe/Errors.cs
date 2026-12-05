using System.Text.Json.Nodes;

namespace PaySafe;

/// <summary>Base class for every exception raised by this SDK.</summary>
public class PaySafeException : Exception
{
    public PaySafeException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

public sealed class ConfigurationException : PaySafeException
{
    public ConfigurationException(string message) : base(message)
    {
    }
}

/// <summary>Raised before any network call when the request fails local validation.</summary>
public sealed class InvalidRequestException : PaySafeException
{
    public InvalidRequestException(string message, string? param = null) : base(message) => Param = param;

    public string? Param { get; }
}

/// <summary>No HTTP response was received (DNS, TLS, socket errors).</summary>
public class ApiConnectionException : PaySafeException
{
    public ApiConnectionException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

public sealed class ApiTimeoutException : ApiConnectionException
{
    public ApiTimeoutException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

/// <summary>The response body exceeded the SDK's size limit. Never retried.</summary>
public sealed class ResponseTooLargeException : ApiConnectionException
{
    public ResponseTooLargeException() : base("Response body exceeds the 16 MB limit")
    {
    }
}

public sealed class PollingTimeoutException : PaySafeException
{
    public PollingTimeoutException(string message, object? lastSeen) : base(message) => LastSeen = lastSeen;

    /// <summary>The last object fetched before giving up.</summary>
    public object? LastSeen { get; }
}

public sealed class SignatureVerificationException : PaySafeException
{
    public const string MissingHeader = "missing_header";
    public const string MalformedHeader = "malformed_header";
    public const string TimestampOutsideTolerance = "timestamp_outside_tolerance";
    public const string SignatureMismatch = "signature_mismatch";
    public const string InvalidPayload = "invalid_payload";

    public SignatureVerificationException(string reason, string message) : base(message) => Reason = reason;

    public string Reason { get; }
}

/// <summary>Everything the API said about an error.</summary>
public sealed record ErrorInfo(
    int Status,
    string Code,
    string Message,
    string? RequestId,
    string? Param,
    IReadOnlyDictionary<string, JsonNode?>? Details,
    string? DocUrl,
    IReadOnlyDictionary<string, string> Headers,
    int? RetryAfter,
    RateLimit? RateLimit);

/// <summary>Any non-2xx response from the API. Subclasses exist for every documented error code.</summary>
public class ApiException : PaySafeException
{
    public ApiException(ErrorInfo info) : base(info.Message) => Info = info;

    public ErrorInfo Info { get; }

    public int Status => Info.Status;

    public string Code => Info.Code;

    public string? RequestId => Info.RequestId;

    public string? Param => Info.Param;

    public IReadOnlyDictionary<string, JsonNode?>? Details => Info.Details;

    public string? DocUrl => Info.DocUrl;

    public IReadOnlyDictionary<string, string> Headers => Info.Headers;

    public int? RetryAfter => Info.RetryAfter;

    public RateLimit? RateLimit => Info.RateLimit;

    /// <summary>Whether the documented retry policy allows retrying with the same idempotency key.</summary>
    public bool IsRetryable =>
        Status == 429 || Status == 503 || Code == "idempotency_in_progress" || (Status >= 500 && Code != "provider_error");

    public override string ToString() => $"{Code} ({Status}) {Message} [{RequestId ?? "no request id"}]";

    internal string? DetailString(string key) =>
        Details != null && Details.TryGetValue(key, out var n) && n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    internal long? DetailLong(string key) =>
        Details != null && Details.TryGetValue(key, out var n) && n is JsonValue v && v.TryGetValue<long>(out var l) ? l : null;
}

public sealed class ValidationException : ApiException
{
    public ValidationException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class AuthenticationException : ApiException
{
    public AuthenticationException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class PermissionException : ApiException
{
    public PermissionException(ErrorInfo info) : base(info)
    {
    }

    public bool IsIpNotAllowed => DetailString("code") is "ip_not_allowed" or "ip_allowlist_empty";

    public string? ObservedIp => DetailString("ip");
}

public sealed class FeatureDisabledException : ApiException
{
    public FeatureDisabledException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class NotFoundException : ApiException
{
    public NotFoundException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class InsufficientFundsException : ApiException
{
    public InsufficientFundsException(ErrorInfo info) : base(info)
    {
    }

    public long? Available => DetailLong("available");

    public long? Requested => DetailLong("requested");
}

public class ConflictException : ApiException
{
    public ConflictException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class IdempotencyConflictException : ConflictException
{
    public IdempotencyConflictException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class IdempotencyInProgressException : ConflictException
{
    public IdempotencyInProgressException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class InvalidStateException : ConflictException
{
    public InvalidStateException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class RateLimitException : ApiException
{
    public RateLimitException(ErrorInfo info) : base(info)
    {
    }

    public string? Scope => DetailString("scope");
}

public sealed class ProviderException : ApiException
{
    public ProviderException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class ProviderUnavailableException : ApiException
{
    public ProviderUnavailableException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class ServiceUnavailableException : ApiException
{
    public ServiceUnavailableException(ErrorInfo info) : base(info)
    {
    }
}

public sealed class InternalException : ApiException
{
    public InternalException(ErrorInfo info) : base(info)
    {
    }
}

internal static class ErrorMapper
{
    private static readonly Dictionary<string, Func<ErrorInfo, ApiException>> ByCode = new()
    {
        ["validation_error"] = i => new ValidationException(i),
        ["authentication_error"] = i => new AuthenticationException(i),
        ["permission_error"] = i => new PermissionException(i),
        ["feature_disabled"] = i => new FeatureDisabledException(i),
        ["not_found"] = i => new NotFoundException(i),
        ["insufficient_funds"] = i => new InsufficientFundsException(i),
        ["conflict"] = i => new ConflictException(i),
        ["idempotency_conflict"] = i => new IdempotencyConflictException(i),
        ["idempotency_in_progress"] = i => new IdempotencyInProgressException(i),
        ["invalid_state"] = i => new InvalidStateException(i),
        ["rate_limited"] = i => new RateLimitException(i),
        ["provider_error"] = i => new ProviderException(i),
        ["provider_unavailable"] = i => new ProviderUnavailableException(i),
        ["service_unavailable"] = i => new ServiceUnavailableException(i),
    };

    private static readonly Dictionary<int, Func<ErrorInfo, ApiException>> ByStatus = new()
    {
        [400] = i => new ValidationException(i),
        [401] = i => new AuthenticationException(i),
        [402] = i => new InsufficientFundsException(i),
        [403] = i => new PermissionException(i),
        [404] = i => new NotFoundException(i),
        [409] = i => new ConflictException(i),
        [429] = i => new RateLimitException(i),
        [503] = i => new ServiceUnavailableException(i),
    };

    public static ApiException FromResponse(ApiResponse response)
    {
        var envelope = response.JsonObject()?["error"] as JsonObject;
        var code = "unknown";
        var message = $"HTTP {response.Status} from the PaySafe API";
        var requestId = response.RequestId;
        string? param = null;
        Dictionary<string, JsonNode?>? details = null;
        string? docUrl = null;
        if (envelope != null)
        {
            code = envelope.String("code") ?? code;
            message = envelope.String("message") ?? message;
            requestId = envelope.String("request_id") ?? requestId;
            param = envelope.String("param");
            docUrl = envelope.String("doc_url");
            if (envelope["details"] is JsonObject d)
            {
                details = d.ToDictionary(kv => kv.Key, kv => kv.Value?.DeepClone());
            }
        }
        else if (response.Body.Length > 0)
        {
            var raw = response.BodyAsString();
            details = new Dictionary<string, JsonNode?> { ["raw"] = raw.Length > 4096 ? raw[..4096] : raw };
        }

        var info = new ErrorInfo(response.Status, code, message, requestId, param, details, docUrl, response.Headers, response.RetryAfter, response.RateLimit);
        if (ByCode.TryGetValue(code, out var byCode))
        {
            return byCode(info);
        }

        if (ByStatus.TryGetValue(response.Status, out var byStatus))
        {
            return byStatus(info);
        }

        return response.Status >= 500 ? new InternalException(info) : new ApiException(info);
    }
}
