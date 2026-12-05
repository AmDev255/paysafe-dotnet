namespace PaySafe.Resources;

public sealed class TopupsResource
{
    public const long MinAmount = 1000;
    public const long MaxAmount = 10_000_000;

    private readonly PaySafeClient _client;

    internal TopupsResource(PaySafeClient client) => _client = client;

    /// <summary>
    /// Opens a top-up into your own balance (202 Accepted). An Idempotency-Key is generated when options has none.
    /// Checkout is null in the first response; call <see cref="GetAsync"/> a moment later to read it.
    /// </summary>
    public async Task<Topup> CreateAsync(CreateTopupParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Amount(parameters.Amount, MinAmount, MaxAmount, "amount");
        Validate.Phone(parameters.Phone, "phone");
        Validate.Enum(parameters.Currency, "currency", new[] { "TZS" });
        Validate.String(parameters.Reference, "reference", 1, 120);
        Validate.String(parameters.Description, "description", 1, 255);
        if (parameters.ExpiresIn != null)
        {
            Validate.Amount(parameters.ExpiresIn.Value, 60, 86400, "expires_in");
        }

        var response = await _client.SendAsync("POST", Support.Path("topups"), null, Support.Encode(parameters), RequestOptions.WithKey(options), cancellationToken).ConfigureAwait(false);
        return Support.Decode<Topup>(response);
    }

    public async Task<Page<Topup>> ListAsync(ListParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var p = parameters ?? new ListParams();
        var response = await _client.SendAsync("GET", Support.Path("topups"), Support.Query(p.Limit, p.Cursor), null, options, cancellationToken).ConfigureAwait(false);
        return Page<Topup>.FromResponse(response, (cursor, ct) => ListAsync(p with { Cursor = cursor }, options, ct));
    }

    /// <summary>The id is the id of the underlying payment (<c>pay_...</c>).</summary>
    public async Task<Topup> GetAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("topups", Validate.Id(id)), null, null, options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<Topup>(response);
    }
}
