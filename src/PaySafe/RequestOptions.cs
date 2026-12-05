namespace PaySafe;

/// <summary>Per-call options.</summary>
public sealed record RequestOptions
{
    /// <summary>Required for payments, refunds and transfers; generated when omitted.</summary>
    public string? IdempotencyKey { get; init; }

    /// <summary>Your own correlation id, 8 to 64 characters of A-Z a-z 0-9 . _ -</summary>
    public string? RequestId { get; init; }

    /// <summary>Per-attempt timeout for this call.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Retries after the first attempt for this call only.</summary>
    public int? MaxRetries { get; init; }

    /// <summary>Extra headers. Authorization, Host and framing headers cannot be set.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    public static RequestOptions WithIdempotencyKey(string key) => new() { IdempotencyKey = key };

    internal static RequestOptions OrDefault(RequestOptions? options) => options ?? new RequestOptions();

    internal static RequestOptions WithKey(RequestOptions? options) => OrDefault(options).WithGeneratedKeyIfMissing();

    internal RequestOptions WithGeneratedKeyIfMissing() =>
        IdempotencyKey != null ? this : this with { IdempotencyKey = Guid.NewGuid().ToString() };

    internal void Check()
    {
        if (IdempotencyKey != null)
        {
            Validate.IdempotencyKey(IdempotencyKey);
        }

        if (RequestId != null)
        {
            Validate.RequestId(RequestId);
        }

        if (MaxRetries is < 0)
        {
            throw new InvalidRequestException("maxRetries must be zero or more");
        }

        if (Timeout is { } t && t <= TimeSpan.Zero)
        {
            throw new InvalidRequestException("timeout must be positive");
        }

        Validate.Headers(Headers);
    }
}

/// <summary>One HTTP attempt. Never contains the key or any body. Status is null when no response arrived.</summary>
public sealed record LogRecord(string Method, string Path, int? Status, int Attempt, TimeSpan Duration, string? RequestId, string? Error);

/// <summary>Options for the WaitForTerminal helpers.</summary>
public sealed record WaitOptions
{
    /// <summary>Time between polls (minimum 500 ms).</summary>
    public TimeSpan? Interval { get; init; }

    /// <summary>Give up after this much waiting.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Called with the status whenever it changes.</summary>
    public Action<string>? OnUpdate { get; init; }

    /// <summary>Return true to stop early.</summary>
    public Func<bool>? ShouldStop { get; init; }
}
