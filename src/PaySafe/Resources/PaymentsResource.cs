using System.Text.Json.Nodes;

namespace PaySafe.Resources;

public sealed class PaymentsResource
{
    public const long MinAmount = 1000;
    public const long MaxAmount = 10_000_000;
    public static readonly IReadOnlyList<string> Channels = new[] { "mpesa", "tigopesa", "airtel", "halopesa" };
    public static readonly IReadOnlyList<string> Statuses = new[]
    {
        "created", "pending", "processing", "requires_action", "succeeded", "failed", "cancelled", "expired", "partially_refunded", "refunded",
    };

    private readonly PaySafeClient _client;

    internal PaymentsResource(PaySafeClient client) => _client = client;

    /// <summary>
    /// Starts a mobile-money charge (202 Accepted). An Idempotency-Key is generated when options has none;
    /// read it from payment.LastResponse.IdempotencyKey and persist it before retrying yourself.
    /// </summary>
    public async Task<Payment> CreateAsync(CreatePaymentParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Amount(parameters.Amount, MinAmount, MaxAmount, "amount");
        Validate.Phone(parameters.Customer?.Phone, "customer.phone");
        Validate.String(parameters.Customer!.Name, "customer.name", 1, 100);
        Validate.String(parameters.Customer.Email, "customer.email", 3, 255);
        Validate.Enum(parameters.Currency, "currency", new[] { "TZS" });
        Validate.Enum(parameters.Channel, "channel", Channels);
        Validate.String(parameters.Reference, "reference", 1, 120);
        Validate.String(parameters.Description, "description", 1, 255);
        Validate.Metadata(parameters.Metadata);
        if (parameters.ExpiresIn != null)
        {
            Validate.Amount(parameters.ExpiresIn.Value, 60, 900, "expires_in");
        }

        var response = await _client.SendAsync("POST", Support.Path("payments"), null, Support.Encode(parameters), RequestOptions.WithKey(options), cancellationToken).ConfigureAwait(false);
        return Support.Decode<Payment>(response);
    }

    public async Task<Page<Payment>> ListAsync(ListPaymentsParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var p = parameters ?? new ListPaymentsParams();
        Validate.Enum(p.Status, "status", Statuses);
        var q = Support.Query(p.Limit, p.Cursor, ("status", p.Status), ("reference", p.Reference), ("customer_phone", p.CustomerPhone), ("created_gte", p.CreatedGte), ("created_lte", p.CreatedLte));
        var response = await _client.SendAsync("GET", Support.Path("payments"), q, null, options, cancellationToken).ConfigureAwait(false);
        return Page<Payment>.FromResponse(response, (cursor, ct) => ListAsync(p with { Cursor = cursor }, options, ct));
    }

    public async Task<Payment> GetAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("payments", Validate.Id(id)), null, null, options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<Payment>(response);
    }

    /// <summary>Only payments in created or pending can be cancelled. The API requires an Idempotency-Key here.</summary>
    public async Task<Payment> CancelAsync(string id, string? reason = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.String(reason, "reason", 0, 255);
        var body = new JsonObject();
        if (reason != null)
        {
            body["reason"] = reason;
        }

        var response = await _client.SendAsync("POST", Support.Path("payments", Validate.Id(id), "cancel"), null, Support.Encode(body), RequestOptions.WithKey(options), cancellationToken).ConfigureAwait(false);
        return Support.Decode<Payment>(response);
    }

    /// <summary>Polls GetAsync until the payment is terminal (default every 2 s, up to 2 min).</summary>
    public Task<Payment> WaitForTerminalAsync(string id, WaitOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Id(id);
        return Support.PollAsync(_client, ct => GetAsync(id, null, ct), p => p.Status, p => p.IsTerminal, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(120), options, $"payment {id}", cancellationToken);
    }
}
