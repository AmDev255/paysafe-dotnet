namespace PaySafe.Resources;

public sealed class BalanceResource
{
    private readonly PaySafeClient _client;

    internal BalanceResource(PaySafeClient client) => _client = client;

    public async Task<Balance> GetAsync(RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("balance"), null, null, options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<Balance>(response);
    }

    /// <summary>Ledger entries, newest first.</summary>
    public async Task<Page<Transaction>> TransactionsAsync(ListParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var p = parameters ?? new ListParams();
        var response = await _client.SendAsync("GET", Support.Path("transactions"), Support.Query(p.Limit, p.Cursor), null, options, cancellationToken).ConfigureAwait(false);
        return Page<Transaction>.FromResponse(response, (cursor, ct) => TransactionsAsync(p with { Cursor = cursor }, options, ct));
    }
}

public sealed class CustomersResource
{
    private readonly PaySafeClient _client;

    internal CustomersResource(PaySafeClient client) => _client = client;

    public async Task<Page<Customer>> ListAsync(ListCustomersParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var p = parameters ?? new ListCustomersParams();
        Validate.String(p.Search, "search", 0, 120);
        var response = await _client.SendAsync("GET", Support.Path("customers"), Support.Query(p.Limit, p.Cursor, ("search", p.Search)), null, options, cancellationToken).ConfigureAwait(false);
        return Page<Customer>.FromResponse(response, (cursor, ct) => ListAsync(p with { Cursor = cursor }, options, ct));
    }

    public async Task<Customer> GetAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("customers", Validate.Id(id)), null, null, options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<Customer>(response);
    }
}

public sealed class EventsResource
{
    private readonly PaySafeClient _client;

    internal EventsResource(PaySafeClient client) => _client = client;

    public async Task<Page<Event>> ListAsync(ListEventsParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var p = parameters ?? new ListEventsParams();
        Validate.Enum(p.Type, "type", Event.Types);
        Validate.DateString(p.From, "from");
        Validate.DateString(p.To, "to");
        if (p.ResourceId != null)
        {
            Validate.Id(p.ResourceId, "resourceId");
        }

        var q = Support.Query(p.Limit, p.Cursor, ("type", p.Type), ("from", p.From), ("to", p.To), ("resourceId", p.ResourceId));
        var response = await _client.SendAsync("GET", Support.Path("events"), q, null, options, cancellationToken).ConfigureAwait(false);
        return Page<Event>.FromResponse(response, (cursor, ct) => ListAsync(p with { Cursor = cursor }, options, ct));
    }

    /// <summary>The event plus every delivery attempt to your endpoints.</summary>
    public async Task<Event> GetAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("events", Validate.Id(id)), null, null, options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<Event>(response);
    }
}
