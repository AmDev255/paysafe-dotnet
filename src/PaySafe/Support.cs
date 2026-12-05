using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PaySafe;

internal static class Support
{
    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan SlowAfter = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SlowInterval = TimeSpan.FromSeconds(5);

    public static string Path(params string[] segments) => "/v1" + string.Concat(segments.Select(s => "/" + Uri.EscapeDataString(s)));

    public static T Decode<T>(ApiResponse response) where T : PaySafeObject
    {
        try
        {
            var model = JsonSerializer.Deserialize<T>(response.Body, PaySafeJson.Options) ?? throw new JsonException("null body");
            model.LastResponse = response;
            return model;
        }
        catch (JsonException e)
        {
            throw InvalidJson(response, e);
        }
    }

    public static T DecodeNode<T>(JsonObject node, ApiResponse response) where T : PaySafeObject
    {
        try
        {
            return node.Deserialize<T>(PaySafeJson.Options) ?? throw new JsonException("null item");
        }
        catch (JsonException e)
        {
            throw InvalidJson(response, e);
        }
    }

    public static byte[] Encode<T>(T parameters) => JsonSerializer.SerializeToUtf8Bytes(parameters, PaySafeJson.Options);

    public static byte[] Encode(JsonObject body) => Encoding.UTF8.GetBytes(body.ToJsonString());

    public static Dictionary<string, string?> Query(int? limit, string? cursor, params (string Key, string? Value)[] extra)
    {
        Validate.Limit(limit);
        Validate.Cursor(cursor);
        var q = new Dictionary<string, string?>();
        if (limit != null)
        {
            q["limit"] = limit.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (cursor != null)
        {
            q["cursor"] = cursor;
        }

        foreach (var (k, v) in extra)
        {
            if (!string.IsNullOrEmpty(v))
            {
                q[k] = v;
            }
        }

        return q;
    }

    public static async Task<T> PollAsync<T>(
        PaySafeClient client,
        Func<CancellationToken, Task<T>> fetch,
        Func<T, string> status,
        Func<T, bool> terminal,
        TimeSpan defaultInterval,
        TimeSpan defaultTimeout,
        WaitOptions? options,
        string what,
        CancellationToken cancellationToken)
        where T : PaySafeObject
    {
        var o = options ?? new WaitOptions();
        var interval = o.Interval ?? defaultInterval;
        if (interval < MinInterval)
        {
            interval = MinInterval;
        }

        var timeout = o.Timeout ?? defaultTimeout;
        var waited = TimeSpan.Zero;
        string? last = null;
        var first = true;
        while (true)
        {
            var obj = await fetch(cancellationToken).ConfigureAwait(false);
            var s = status(obj);
            if (o.OnUpdate != null && (first || s != last))
            {
                o.OnUpdate(s);
            }

            first = false;
            last = s;
            if (terminal(obj))
            {
                return obj;
            }

            if (o.ShouldStop?.Invoke() == true)
            {
                throw new PollingTimeoutException($"Polling for {what} was cancelled", obj);
            }

            if (waited >= timeout)
            {
                throw new PollingTimeoutException($"{what} did not reach a terminal state within {timeout}", obj);
            }

            var delay = interval;
            if (waited >= SlowAfter && delay < SlowInterval)
            {
                delay = SlowInterval;
            }

            var remaining = timeout - waited;
            if (delay > remaining)
            {
                delay = remaining;
            }

            await client.PauseAsync(delay, cancellationToken).ConfigureAwait(false);
            waited += delay;
        }
    }

    private static ApiException InvalidJson(ApiResponse response, JsonException e) =>
        new(new ErrorInfo(response.Status, "invalid_json", "The API returned a body this SDK could not parse: " + e.Message,
            response.RequestId, null, null, null, response.Headers, null, null));
}
