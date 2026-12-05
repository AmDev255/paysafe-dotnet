using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PaySafe;

/// <summary>Every API object carries the response it came from.</summary>
public abstract record PaySafeObject
{
    [JsonIgnore]
    public ApiResponse? LastResponse { get; internal set; }
}

public sealed record PaymentCustomer
{
    public string Phone { get; init; } = "";
    public string? Name { get; init; }
    public string? Email { get; init; }
}

public sealed record TopupCheckout
{
    public string? PayToken { get; init; }
    public string? Qr { get; init; }
    public string? Url { get; init; }
}

/// <summary>A payment into your own project balance. Its Id is the id of the underlying payment (pay_...).</summary>
public sealed record Topup : PaySafeObject
{
    public string Id { get; init; } = "";
    public string Object { get; init; } = "topup";
    public string Status { get; init; } = "";
    public long Amount { get; init; }
    public string Currency { get; init; } = "TZS";
    public long? Fee { get; init; }
    public long? Net { get; init; }
    public string? Phone { get; init; }
    public bool Prompt { get; init; } = true;
    public TopupCheckout? Checkout { get; init; }
    public string? Reference { get; init; }
    public string? Description { get; init; }
    public PaymentFailure? Failure { get; init; }
    public bool Livemode { get; init; }
    public string? ExpiresAt { get; init; }
    public string? SucceededAt { get; init; }
    public string CreatedAt { get; init; } = "";
    public string UpdatedAt { get; init; } = "";

    [JsonIgnore]
    public bool IsTerminal => Payment.TerminalStatuses.Contains(Status);

    [JsonIgnore]
    public bool IsSuccessful => Payment.SuccessfulStatuses.Contains(Status);
}

public sealed record PaymentFailure
{
    public string? Code { get; init; }
    public string? Message { get; init; }
}

public sealed record Payment : PaySafeObject
{
    public static readonly IReadOnlyList<string> TerminalStatuses = new[] { "succeeded", "failed", "cancelled", "expired", "partially_refunded", "refunded" };
    public static readonly IReadOnlyList<string> SuccessfulStatuses = new[] { "succeeded", "partially_refunded", "refunded" };

    public string Id { get; init; } = "";
    public string Object { get; init; } = "payment";
    public string Status { get; init; } = "";
    public long Amount { get; init; }
    public string Currency { get; init; } = "TZS";
    public long AmountRefunded { get; init; }
    public long? Fee { get; init; }
    public long? Net { get; init; }
    public PaymentCustomer? Customer { get; init; }
    public string? Channel { get; init; }
    public string? Reference { get; init; }
    public string? Description { get; init; }
    public string? PaymentLink { get; init; }
    public JsonObject? Metadata { get; init; }
    public PaymentFailure? Failure { get; init; }
    public bool Livemode { get; init; }
    public string? ExpiresAt { get; init; }
    public string? SucceededAt { get; init; }
    public string CreatedAt { get; init; } = "";
    public string UpdatedAt { get; init; } = "";

    [JsonIgnore]
    public bool IsTerminal => TerminalStatuses.Contains(Status);

    [JsonIgnore]
    public bool IsSuccessful => SuccessfulStatuses.Contains(Status);
}

public sealed record PaymentLink : PaySafeObject
{
    public string Id { get; init; } = "";
    public string Object { get; init; } = "payment_link";
    public string Url { get; init; } = "";
    public string Title { get; init; } = "";
    public string? Description { get; init; }
    public string AmountType { get; init; } = "fixed";
    public long? Amount { get; init; }
    public long? MinAmount { get; init; }
    public long? MaxAmount { get; init; }
    public string Currency { get; init; } = "TZS";
    public bool CollectName { get; init; }
    public bool CollectEmail { get; init; }
    public long? MaxPayments { get; init; }
    public long PaidCount { get; init; }
    public long PaidAmount { get; init; }
    public string? ExpiresAt { get; init; }
    public string Status { get; init; } = "";
    public string State { get; init; } = "";
    public string? SuccessMessage { get; init; }
    public string? RedirectUrl { get; init; }
    public string? Logo { get; init; }
    public string? LogoUrl { get; init; }
    public string? AccentColor { get; init; }
    public bool Livemode { get; init; }
    public string CreatedAt { get; init; } = "";
    public string UpdatedAt { get; init; } = "";
}

public sealed record ControlNumberPayer
{
    public string Name { get; init; } = "";
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Reference { get; init; }
}

public sealed record ControlNumberEntry
{
    public string Id { get; init; } = "";
    public string Object { get; init; } = "control_number_entry";
    public string ControlNumber { get; init; } = "";
    public string Source { get; init; } = "";
    public string? Payment { get; init; }
    public long Amount { get; init; }
    public string Currency { get; init; } = "TZS";
    public string Method { get; init; } = "";
    public string? ProviderReference { get; init; }
    public string PaidAt { get; init; } = "";
    public string Status { get; init; } = "";
    public string? ReceiptNumber { get; init; }
    public string? RecordedBy { get; init; }
    public string? VerifiedBy { get; init; }
    public string? VerifiedAt { get; init; }
    public string? RejectedAt { get; init; }
    public string? RejectReason { get; init; }
    public string? ReversedAt { get; init; }
    public string? ReverseReason { get; init; }
    public string? Note { get; init; }
    public string CreatedAt { get; init; } = "";
}

/// <summary>A control number; Entries is only populated by ControlNumbers.GetAsync.</summary>
public sealed record ControlNumber : PaySafeObject
{
    public string Id { get; init; } = "";
    public string Object { get; init; } = "control_number";
    public string Number { get; init; } = "";
    public string Formatted { get; init; } = "";
    public string? Batch { get; init; }
    public string? Customer { get; init; }
    public ControlNumberPayer Payer { get; init; } = new();
    public string Title { get; init; } = "";
    public string? Description { get; init; }
    public string? Reference { get; init; }
    public string? PaymentType { get; init; }
    public string Mode { get; init; } = "full";
    public long Amount { get; init; }
    public long PaidAmount { get; init; }
    public long Balance { get; init; }
    public long ProgressPercent { get; init; }
    public string Currency { get; init; } = "TZS";
    public long PaymentCount { get; init; }
    public string Status { get; init; } = "";
    public string PaymentStatus { get; init; } = "";
    public string? Notes { get; init; }
    public JsonObject? Metadata { get; init; }
    public string IssuedAt { get; init; } = "";
    public string? ExpiresAt { get; init; }
    public string? PaidAt { get; init; }
    public string? LastPaidAt { get; init; }
    public string? CancelledAt { get; init; }
    public string? CancelReason { get; init; }
    public string PayUrl { get; init; } = "";
    public bool Livemode { get; init; }
    public string? Image { get; init; }
    public string? ImageUrl { get; init; }
    public string CreatedAt { get; init; } = "";
    public IReadOnlyList<ControlNumberEntry> Entries { get; init; } = Array.Empty<ControlNumberEntry>();

    [JsonIgnore]
    public bool IsTerminal => Status is "paid" or "expired" or "cancelled";
}

public sealed record TransferParty
{
    public string? Handle { get; init; }
    public string Name { get; init; } = "";
    public string Organization { get; init; } = "";
    public bool Verified { get; init; }
}

public sealed record Transfer : PaySafeObject
{
    public string Id { get; init; } = "";
    public string Object { get; init; } = "transfer";
    public string Direction { get; init; } = "";
    public long Amount { get; init; }
    public string Currency { get; init; } = "TZS";
    public string? Note { get; init; }
    public string Status { get; init; } = "";
    public TransferParty From { get; init; } = new();
    public TransferParty To { get; init; } = new();
    public bool Livemode { get; init; }
    public string CreatedAt { get; init; } = "";
    public string? CompletedAt { get; init; }

    [JsonIgnore]
    public bool IsTerminal => Status is "completed" or "rejected" or "reversed";
}

public sealed record Refund : PaySafeObject
{
    public string Id { get; init; } = "";
    public string Object { get; init; } = "refund";
    public string Payment { get; init; } = "";
    public long Amount { get; init; }
    public string Currency { get; init; } = "TZS";
    public string Status { get; init; } = "";
    public string? Reason { get; init; }
    public string? FailureReason { get; init; }
    public JsonObject? Metadata { get; init; }
    public string CreatedAt { get; init; } = "";
    public string? CompletedAt { get; init; }

    [JsonIgnore]
    public bool IsTerminal => Status is "succeeded" or "failed" or "rejected";

    [JsonIgnore]
    public bool IsSuccessful => Status == "succeeded";
}

public sealed record Money
{
    public long Amount { get; init; }
    public string Currency { get; init; } = "TZS";
}

public sealed record Balance : PaySafeObject
{
    public string Object { get; init; } = "balance";
    public bool Livemode { get; init; }
    public IReadOnlyList<Money> Available { get; init; } = Array.Empty<Money>();
    public IReadOnlyList<Money> Pending { get; init; } = Array.Empty<Money>();

    public long AvailableAmount(string currency = "TZS") => Available.FirstOrDefault(m => m.Currency == currency)?.Amount ?? 0;

    public long PendingAmount(string currency = "TZS") => Pending.FirstOrDefault(m => m.Currency == currency)?.Amount ?? 0;
}

public sealed record Transaction : PaySafeObject
{
    public string Id { get; init; } = "";
    public string Object { get; init; } = "transaction";
    public string Type { get; init; } = "";
    public string Direction { get; init; } = "";
    public string Bucket { get; init; } = "";
    public long Amount { get; init; }
    public long BalanceAfter { get; init; }
    public string Currency { get; init; } = "TZS";
    public JsonObject? Source { get; init; }
    public string? Description { get; init; }
    public string CreatedAt { get; init; } = "";
}

public sealed record Customer : PaySafeObject
{
    public string Id { get; init; } = "";
    public string Object { get; init; } = "customer";
    public string Phone { get; init; } = "";
    public string? Name { get; init; }
    public string? Email { get; init; }
    public long? TotalPaid { get; init; }
    public long? PaymentCount { get; init; }
    public string? FirstSeenAt { get; init; }
    public string? LastSeenAt { get; init; }
}

/// <summary>A webhook endpoint; Secret is only present on the create response.</summary>
public sealed record WebhookEndpoint : PaySafeObject
{
    public string Id { get; init; } = "";
    public string Object { get; init; } = "webhook_endpoint";
    public bool Livemode { get; init; }
    public string Url { get; init; } = "";
    public string? Description { get; init; }
    public IReadOnlyList<string> Events { get; init; } = Array.Empty<string>();
    public string Status { get; init; } = "";
    public long FailureStreak { get; init; }
    public string? DisabledReason { get; init; }
    public string? DisabledAt { get; init; }
    public string CreatedAt { get; init; } = "";
    public string UpdatedAt { get; init; } = "";
    public string? Secret { get; init; }

    [JsonIgnore]
    public bool IsEnabled => Status == "ENABLED";
}

public sealed record WebhookDelivery
{
    public string Id { get; init; } = "";
    public string Object { get; init; } = "webhook_delivery";
    public string EndpointId { get; init; } = "";
    public string EventId { get; init; } = "";
    public long Attempt { get; init; }
    public string Status { get; init; } = "";
    public bool IsReplay { get; init; }
    public int? ResponseStatus { get; init; }
    public string? ResponseBody { get; init; }
    public long? LatencyMs { get; init; }
    public string? Error { get; init; }
    public string ScheduledAt { get; init; } = "";
    public string? DeliveredAt { get; init; }
    public string? NextRetryAt { get; init; }
}

public sealed record EventData
{
    public JsonObject Object { get; init; } = new();
}

/// <summary>A webhook event; Deliveries is populated by Events.GetAsync.</summary>
public sealed record Event : PaySafeObject
{
    public static readonly IReadOnlyList<string> Types = new[]
    {
        "payment.pending", "payment.processing", "payment.requires_action", "payment.succeeded", "payment.failed", "payment.expired", "payment.cancelled",
        "refund.pending", "refund.succeeded", "refund.failed",
        "payout.processing", "payout.paid", "payout.failed",
        "transfer.sent", "transfer.received", "transfer.in_review", "transfer.rejected", "transfer.reversed",
        "control_number.partially_paid", "control_number.paid", "control_number.expired", "control_number.cancelled",
    };

    public string Id { get; init; } = "";
    public string Object { get; init; } = "event";
    public string Type { get; init; } = "";
    public string ApiVersion { get; init; } = "";
    public bool Livemode { get; init; }
    public long Created { get; init; }
    public string CreatedAt { get; init; } = "";
    public EventData Data { get; init; } = new();
    public IReadOnlyList<WebhookDelivery> Deliveries { get; init; } = Array.Empty<WebhookDelivery>();

    [JsonIgnore]
    public JsonObject DataObject => Data.Object;

    public Payment? Payment() => DecodeIf<Payment>("payment.");

    public Refund? Refund() => DecodeIf<Refund>("refund.");

    public Transfer? Transfer() => DecodeIf<Transfer>("transfer.");

    public ControlNumber? ControlNumber() => DecodeIf<ControlNumber>("control_number.");

    private T? DecodeIf<T>(string prefix) where T : PaySafeObject
    {
        if (!Type.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            return Data.Object.Deserialize<T>(PaySafeJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
