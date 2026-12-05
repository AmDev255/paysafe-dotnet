using System.Text.Json.Nodes;

namespace PaySafe.Resources;

public sealed class WebhookEndpointsResource
{
    private readonly PaySafeClient _client;

    internal WebhookEndpointsResource(PaySafeClient client) => _client = client;

    /// <summary>Every endpoint of the project; the API does not paginate this resource.</summary>
    public async Task<IReadOnlyList<WebhookEndpoint>> ListAsync(RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("webhook-endpoints"), null, null, options, cancellationToken).ConfigureAwait(false);
        var items = new List<WebhookEndpoint>();
        if (response.JsonObject()?["data"] is JsonArray array)
        {
            foreach (var element in array)
            {
                if (element is JsonObject obj)
                {
                    var model = Support.DecodeNode<WebhookEndpoint>(obj, response);
                    model.LastResponse = response;
                    items.Add(model);
                }
            }
        }

        return items;
    }

    /// <summary>Registers an endpoint. The signing secret is only returned here; store it immediately.</summary>
    public async Task<WebhookEndpoint> CreateAsync(CreateWebhookEndpointParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Required(parameters.Url, "url");
        Validate.Url(parameters.Url, "url", 500);
        Validate.String(parameters.Description, "description", 0, 255);
        ValidateEvents(parameters.Events);
        var response = await _client.SendAsync("POST", Support.Path("webhook-endpoints"), null, Support.Encode(parameters), options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<WebhookEndpoint>(response);
    }

    public async Task<WebhookEndpoint> GetAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.SendAsync("GET", Support.Path("webhook-endpoints", Validate.Id(id)), null, null, options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<WebhookEndpoint>(response);
    }

    public async Task<WebhookEndpoint> UpdateAsync(string id, UpdateWebhookEndpointParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        Validate.Url(parameters.Url, "url", 500);
        Validate.String(parameters.Description, "description", 0, 255);
        Validate.Enum(parameters.Status, "status", new[] { "ENABLED", "DISABLED" });
        ValidateEvents(parameters.Events);
        var response = await _client.SendAsync("PATCH", Support.Path("webhook-endpoints", Validate.Id(id)), null, Support.Encode(parameters), options, cancellationToken).ConfigureAwait(false);
        return Support.Decode<WebhookEndpoint>(response);
    }

    public async Task DeleteAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        await _client.SendAsync("DELETE", Support.Path("webhook-endpoints", Validate.Id(id)), null, null, options, cancellationToken).ConfigureAwait(false);
    }

    private static void ValidateEvents(IReadOnlyList<string>? events)
    {
        if (events == null)
        {
            return;
        }

        if (events.Count == 0)
        {
            throw new InvalidRequestException("events must be a non-empty list of event types or [\"*\"]", "events");
        }

        foreach (var e in events)
        {
            if (e != "*" && !Event.Types.Contains(e))
            {
                throw new InvalidRequestException($"Unknown event type {e}", "events");
            }
        }
    }
}
