namespace PaySafe.Resources;

public sealed class RefundsResource
{
    public static readonly IReadOnlyList<string> Reasons = new[] { "requested_by_customer", "duplicate", "fraudulent", "other" };
    public static readonly IReadOnlyList<string> Statuses = new[] { "pending", "processing", "succeeded", "failed", "rejected" };

    private readonly PaySafeClient _client;

    internal RefundsResource(PaySafeClient client) => _client = client;

    /// <summary>Refunds a succeeded payment (202 Accepted). Omit Amount to refund the remaining balance.</summary>
    public async Task<Refund> CreateAsync(CreateRefundParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Id(parameters.Payment, "payment");
        Validate.OptionalAmount(parameters.Amount, 1, long.MaxValue, "amount");
        Validate.Enum(parameters.Reason, "reason", Reasons);
        Validate.Metadata(parameters.Metadata);
        var response = await _client.SendAsync("POST", Support.Path("refunds"), null, Support.Encode(parameters), RequestOptions.WithKey(options), cancellationToken).ConfigureAwait(false);
        return Support.Decode<Refund>(response);
    }

    public async Task<Page<Refund>> ListAsync(ListRefundsParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var p = parameters ?? new ListRefundsParams();
        Validate.Enum(p.Status, "status", Statuses);
        if (p.Payment != null)
        {
            Validate.Id(p.Payment, "payment");
        }

        var response = await _client.SendAsync("GET", Support.Path("refunds"), Support.Query(p.Limit, p.Cursor, ("payment", p.Payment), ("status", p.Status)), null, options, cancellationToken).ConfigureAwait(false);
        return Page<Refund>.FromResponse(response, (cursor, ct) => ListAsync(p with { Cursor = cursor }, options, ct));
    }

    public async Task<Refund> GetAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("refunds", Validate.Id(id)), null, null, options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<Refund>(response);
    }

    public Task<Refund> WaitForTerminalAsync(string id, WaitOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Id(id);
        return Support.PollAsync(_client, ct => GetAsync(id, null, ct), r => r.Status, r => r.IsTerminal, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(60), options, $"refund {id}", cancellationToken);
    }
}
