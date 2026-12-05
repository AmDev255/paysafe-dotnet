namespace PaySafe.Resources;

public sealed class TransfersResource
{
    private readonly PaySafeClient _client;

    internal TransfersResource(PaySafeClient client) => _client = client;

    /// <summary>Moves money from this project's available balance to another PaySafe project (201).</summary>
    public async Task<Transfer> CreateAsync(CreateTransferParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Required(parameters.To, "to");
        Validate.String(parameters.To, "to", 3, 31);
        Validate.Amount(parameters.Amount, 1, long.MaxValue, "amount");
        Validate.Enum(parameters.Currency, "currency", new[] { "TZS" });
        Validate.String(parameters.Note, "note", 0, 140);
        var response = await _client.SendAsync("POST", Support.Path("transfers"), null, Support.Encode(parameters), RequestOptions.WithKey(options), cancellationToken).ConfigureAwait(false);
        return Support.Decode<Transfer>(response);
    }

    public async Task<Page<Transfer>> ListAsync(ListParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var p = parameters ?? new ListParams();
        var response = await _client.SendAsync("GET", Support.Path("transfers"), Support.Query(p.Limit, p.Cursor), null, options, cancellationToken).ConfigureAwait(false);
        return Page<Transfer>.FromResponse(response, (cursor, ct) => ListAsync(p with { Cursor = cursor }, options, ct));
    }

    public async Task<Transfer> GetAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("transfers", Validate.Id(id)), null, null, options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<Transfer>(response);
    }

    public Task<Transfer> WaitForTerminalAsync(string id, WaitOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Id(id);
        return Support.PollAsync(_client, ct => GetAsync(id, null, ct), t => t.Status, t => t.IsTerminal, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(120), options, $"transfer {id}", cancellationToken);
    }
}
