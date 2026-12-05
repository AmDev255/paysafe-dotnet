using System.Text.Json.Nodes;

namespace PaySafe;

// Request parameters. Null properties are omitted from the JSON.

public sealed record CustomerParams(string Phone)
{
    public string? Name { get; init; }
    public string? Email { get; init; }
}

public sealed record CreatePaymentParams(long Amount, CustomerParams Customer)
{
    public string? Currency { get; init; }
    public string? Reference { get; init; }
    public string? Description { get; init; }
    public JsonObject? Metadata { get; init; }
    public int? ExpiresIn { get; init; }

    /// <summary>mpesa, tigopesa, airtel or halopesa; inferred from the phone prefix when omitted.</summary>
    public string? Channel { get; init; }
}

public sealed record ListPaymentsParams
{
    public int? Limit { get; init; }
    public string? Cursor { get; init; }
    public string? Status { get; init; }
    public string? Reference { get; init; }
    public string? CustomerPhone { get; init; }
    public string? CreatedGte { get; init; }
    public string? CreatedLte { get; init; }
}

public sealed record CreatePaymentLinkParams(string Title)
{
    public string? Description { get; init; }
    public long? Amount { get; init; }
    public long? MinAmount { get; init; }
    public long? MaxAmount { get; init; }
    public string? Currency { get; init; }
    public bool? CollectName { get; init; }
    public bool? CollectEmail { get; init; }
    public long? MaxPayments { get; init; }

    /// <summary>RFC 3339 timestamp.</summary>
    public string? ExpiresAt { get; init; }
    public string? SuccessMessage { get; init; }
    public string? RedirectUrl { get; init; }
    public string? Logo { get; init; }
    public string? AccentColor { get; init; }
}

public sealed record UpdatePaymentLinkParams
{
    public string? Title { get; init; }
    public string? Description { get; init; }
    public long? MaxPayments { get; init; }
    public string? ExpiresAt { get; init; }

    /// <summary>active, paused or archived.</summary>
    public string? Status { get; init; }
    public string? SuccessMessage { get; init; }
    public string? RedirectUrl { get; init; }
    public bool? CollectName { get; init; }
    public bool? CollectEmail { get; init; }
    public string? Logo { get; init; }
    public string? AccentColor { get; init; }
}

public sealed record ListPaymentLinksParams
{
    public int? Limit { get; init; }
    public string? Cursor { get; init; }
    public string? Status { get; init; }
}

public sealed record Instalment(long Amount, string DueAt);

public sealed record CreateControlNumberParams(string PayerName, string Title, long Amount)
{
    public string? PayerPhone { get; init; }
    public string? PayerEmail { get; init; }
    public string? PayerReference { get; init; }
    public string? Description { get; init; }
    public string? Reference { get; init; }
    public string? PaymentType { get; init; }

    /// <summary>full or instalment.</summary>
    public string? Mode { get; init; }
    public string? Currency { get; init; }

    /// <summary>RFC 3339 instant or YYYY-MM-DD.</summary>
    public string? ExpiresAt { get; init; }
    public string? Notes { get; init; }
    public IReadOnlyList<Instalment>? Instalments { get; init; }
    public JsonObject? Metadata { get; init; }
    public string? Image { get; init; }
}

public sealed record ListControlNumbersParams
{
    public int? Limit { get; init; }
    public string? Cursor { get; init; }
    public string? Status { get; init; }
    public string? State { get; init; }
    public string? Batch { get; init; }
    public string? Customer { get; init; }
    public string? Q { get; init; }
}

public sealed record CreateRefundParams(string Payment)
{
    /// <summary>Omit to refund the remaining balance.</summary>
    public long? Amount { get; init; }

    /// <summary>requested_by_customer, duplicate, fraudulent or other.</summary>
    public string? Reason { get; init; }
    public JsonObject? Metadata { get; init; }
}

public sealed record ListRefundsParams
{
    public int? Limit { get; init; }
    public string? Cursor { get; init; }
    public string? Payment { get; init; }
    public string? Status { get; init; }
}

public sealed record CreateTopupParams(long Amount, string Phone)
{
    /// <summary>Push a mobile-money prompt to Phone (API default true); false opens the order only.</summary>
    public bool? Prompt { get; init; }
    public string? Currency { get; init; }
    public string? Reference { get; init; }
    public string? Description { get; init; }

    /// <summary>Seconds until an unpaid top-up expires, 60 to 86400 (API default 1800).</summary>
    public int? ExpiresIn { get; init; }
}

public sealed record ListParams
{
    public int? Limit { get; init; }
    public string? Cursor { get; init; }
}

public sealed record ListCustomersParams
{
    public int? Limit { get; init; }
    public string? Cursor { get; init; }
    public string? Search { get; init; }
}

public sealed record CreateTransferParams(string To, long Amount)
{
    public string? Currency { get; init; }
    public string? Note { get; init; }
}

public sealed record CreateWebhookEndpointParams(string Url)
{
    public string? Description { get; init; }
    public IReadOnlyList<string>? Events { get; init; }
}

public sealed record UpdateWebhookEndpointParams
{
    public string? Url { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string>? Events { get; init; }

    /// <summary>ENABLED or DISABLED.</summary>
    public string? Status { get; init; }
}

public sealed record ListEventsParams
{
    public int? Limit { get; init; }
    public string? Cursor { get; init; }
    public string? Type { get; init; }
    public string? From { get; init; }
    public string? To { get; init; }
    public string? ResourceId { get; init; }
}
