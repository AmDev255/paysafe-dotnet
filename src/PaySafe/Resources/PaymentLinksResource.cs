namespace PaySafe.Resources;

public sealed class PaymentLinksResource
{
    public static readonly IReadOnlyList<string> Statuses = new[] { "active", "paused", "archived" };

    private readonly PaySafeClient _client;

    internal PaymentLinksResource(PaySafeClient client) => _client = client;

    public async Task<PaymentLink> CreateAsync(CreatePaymentLinkParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.String(parameters.Title, "title", 2, 120);
        Validate.String(parameters.Description, "description", 1, 1000);
        Validate.OptionalAmount(parameters.Amount, PaymentsResource.MinAmount, PaymentsResource.MaxAmount, "amount");
        Validate.OptionalAmount(parameters.MinAmount, PaymentsResource.MinAmount, PaymentsResource.MaxAmount, "min_amount");
        Validate.OptionalAmount(parameters.MaxAmount, PaymentsResource.MinAmount, PaymentsResource.MaxAmount, "max_amount");
        Validate.Enum(parameters.Currency, "currency", new[] { "TZS" });
        Validate.OptionalAmount(parameters.MaxPayments, 1, 1_000_000, "max_payments");
        Validate.DateString(parameters.ExpiresAt, "expires_at");
        Validate.String(parameters.SuccessMessage, "success_message", 1, 255);
        Validate.Url(parameters.RedirectUrl, "redirect_url", 500);
        Validate.String(parameters.Logo, "logo", 0, 240);
        Validate.String(parameters.AccentColor, "accent_color", 0, 32);
        var response = await _client.SendAsync("POST", Support.Path("payment-links"), null, Support.Encode(parameters), options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<PaymentLink>(response);
    }

    public async Task<Page<PaymentLink>> ListAsync(ListPaymentLinksParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var p = parameters ?? new ListPaymentLinksParams();
        Validate.Enum(p.Status, "status", Statuses);
        var response = await _client.SendAsync("GET", Support.Path("payment-links"), Support.Query(p.Limit, p.Cursor, ("status", p.Status)), null, options, cancellationToken).ConfigureAwait(false);
        return Page<PaymentLink>.FromResponse(response, (cursor, ct) => ListAsync(p with { Cursor = cursor }, options, ct));
    }

    public async Task<PaymentLink> GetAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("payment-links", Validate.Id(id)), null, null, options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<PaymentLink>(response);
    }

    /// <summary>Pause, resume, archive or edit a link. The amount cannot be changed; archiving is permanent.</summary>
    public async Task<PaymentLink> UpdateAsync(string id, UpdatePaymentLinkParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.String(parameters.Title, "title", 2, 120);
        Validate.Enum(parameters.Status, "status", Statuses);
        Validate.String(parameters.Description, "description", 1, 1000);
        Validate.OptionalAmount(parameters.MaxPayments, 1, 1_000_000, "max_payments");
        Validate.DateString(parameters.ExpiresAt, "expires_at");
        Validate.String(parameters.SuccessMessage, "success_message", 1, 255);
        Validate.Url(parameters.RedirectUrl, "redirect_url", 500);
        Validate.String(parameters.Logo, "logo", 0, 240);
        Validate.String(parameters.AccentColor, "accent_color", 0, 32);
        var response = await _client.SendAsync("PATCH", Support.Path("payment-links", Validate.Id(id)), null, Support.Encode(parameters), options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<PaymentLink>(response);
    }

    public Task<PaymentLink> PauseAsync(string id, CancellationToken cancellationToken = default) => UpdateAsync(id, new UpdatePaymentLinkParams { Status = "paused" }, null, cancellationToken);

    public Task<PaymentLink> ResumeAsync(string id, CancellationToken cancellationToken = default) => UpdateAsync(id, new UpdatePaymentLinkParams { Status = "active" }, null, cancellationToken);

    public Task<PaymentLink> ArchiveAsync(string id, CancellationToken cancellationToken = default) => UpdateAsync(id, new UpdatePaymentLinkParams { Status = "archived" }, null, cancellationToken);
}
