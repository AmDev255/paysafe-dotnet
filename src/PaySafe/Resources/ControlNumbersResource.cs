using System.Text.Json.Nodes;

namespace PaySafe.Resources;

public sealed class ControlNumbersResource
{
    public const long MaxAmount = 1_000_000_000_000L;
    public static readonly IReadOnlyList<string> Statuses = new[] { "active", "paid", "expired", "cancelled" };
    public static readonly IReadOnlyList<string> States = new[] { "unpaid", "partial", "paid", "overdue" };
    public static readonly IReadOnlyList<string> Modes = new[] { "full", "instalment" };

    private readonly PaySafeClient _client;

    internal ControlNumbersResource(PaySafeClient client) => _client = client;

    /// <summary>Issues a 12-digit pay-by-reference number (201). The number itself is assigned by the server.</summary>
    public async Task<ControlNumber> CreateAsync(CreateControlNumberParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Required(parameters.PayerName, "payer_name");
        Validate.Required(parameters.Title, "title");
        Validate.String(parameters.PayerName, "payer_name", 1, 120);
        Validate.String(parameters.PayerPhone, "payer_phone", 0, 20);
        Validate.String(parameters.PayerEmail, "payer_email", 0, 255);
        Validate.String(parameters.PayerReference, "payer_reference", 0, 120);
        Validate.String(parameters.Title, "title", 1, 150);
        Validate.String(parameters.Description, "description", 0, 500);
        Validate.String(parameters.Reference, "reference", 0, 120);
        Validate.String(parameters.PaymentType, "payment_type", 0, 60);
        Validate.String(parameters.Notes, "notes", 0, 1000);
        Validate.String(parameters.Image, "image", 0, 240);
        Validate.Enum(parameters.Mode, "mode", Modes);
        Validate.Enum(parameters.Currency, "currency", new[] { "TZS" });
        Validate.Amount(parameters.Amount, 1, MaxAmount, "amount");
        Validate.Metadata(parameters.Metadata);
        Validate.DateString(parameters.ExpiresAt, "expires_at");
        if (parameters.Instalments != null)
        {
            if (parameters.Instalments.Count == 0)
            {
                throw new InvalidRequestException("instalments must be a non-empty list", "instalments");
            }

            for (var i = 0; i < parameters.Instalments.Count; i++)
            {
                var item = parameters.Instalments[i];
                Validate.Amount(item.Amount, 1, MaxAmount, $"instalments[{i}].amount");
                Validate.Required(item.DueAt, $"instalments[{i}].due_at");
                Validate.DateString(item.DueAt, $"instalments[{i}].due_at");
            }
        }

        var response = await _client.SendAsync("POST", Support.Path("control-numbers"), null, Support.Encode(parameters), options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<ControlNumber>(response);
    }

    public async Task<Page<ControlNumber>> ListAsync(ListControlNumbersParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var p = parameters ?? new ListControlNumbersParams();
        Validate.Enum(p.Status, "status", Statuses);
        Validate.Enum(p.State, "state", States);
        Validate.String(p.Q, "q", 0, 80);
        var q = Support.Query(p.Limit, p.Cursor, ("status", p.Status), ("state", p.State), ("batch", p.Batch), ("customer", p.Customer), ("q", p.Q));
        var response = await _client.SendAsync("GET", Support.Path("control-numbers"), q, null, options, cancellationToken).ConfigureAwait(false);
        return Page<ControlNumber>.FromResponse(response, (cursor, ct) => ListAsync(p with { Cursor = cursor }, options, ct));
    }

    /// <summary>The number with every payment entry recorded against it.</summary>
    public async Task<ControlNumber> GetAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("control-numbers", Validate.Id(id)), null, null, options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<ControlNumber>(response);
    }

    /// <summary>Only active numbers can be cancelled; the reason (3 to 500 characters) is kept on the number.</summary>
    public async Task<ControlNumber> CancelAsync(string id, string reason, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Required(reason, "reason");
        Validate.String(reason, "reason", 3, 500);
        var body = new JsonObject { ["reason"] = reason };
        var response = await _client.SendAsync("POST", Support.Path("control-numbers", Validate.Id(id), "cancel"), null, Support.Encode(body), options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<ControlNumber>(response);
    }
}
