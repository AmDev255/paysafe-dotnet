using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PaySafe.Tests;

internal static class Fixtures
{
    public const string TestKey = "paysafe_test_9f2Kx7Qm3Rt8Vw2Yz5Ab1Cd4Ef6Gh9Jk";
    public const string RequestId = "req_01J7A9Q0K3M4N5P6R7S8T9V0W1";

    private static readonly string Dir = Locate();

    public static JsonObject Load(string name) => (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Dir, name + ".json")))!;

    /// <summary>The first 2xx response of an operation fixture.</summary>
    public static (int Status, JsonNode? Body, Dictionary<string, string> Headers) SuccessOf(JsonObject fixture)
    {
        var responses = fixture["responses"]!.AsObject();
        var code = responses.First(kv => kv.Key.StartsWith('2')).Key;
        var r = responses[code]!.AsObject();
        return (int.Parse(code), r["body"], HeaderMap(r["headers"]));
    }

    public static Dictionary<string, string> HeaderMap(JsonNode? node) =>
        node is JsonObject o ? o.ToDictionary(kv => kv.Key, kv => kv.Value!.GetValue<string>()) : new Dictionary<string, string>();

    public static string? Str(this JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static int? Int(this JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<int>(out var i) ? i : null;

    public static long? Long(this JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<long>(out var l) ? l : null;

    public static bool? Bool(this JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    public static JsonObject? Obj(this JsonObject o, string key) => o[key] as JsonObject;

    public static JsonArray? Arr(this JsonObject o, string key) => o[key] as JsonArray;

    private static string Locate()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "fixtures", "index.json");
            if (File.Exists(candidate))
            {
                return Path.Combine(dir.FullName, "fixtures");
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("tests/fixtures not found");
    }
}

internal sealed record RecordedRequest(string Method, Uri Uri, Dictionary<string, string> Headers, byte[] Body)
{
    public string Path => Uri.AbsolutePath;

    public string PathAndQuery => Uri.PathAndQuery;

    public string? Header(string name) => Headers.TryGetValue(name.ToLowerInvariant(), out var v) ? v : null;

    public string BodyText => Encoding.UTF8.GetString(Body);
}

internal sealed class FakeHandler : HttpMessageHandler
{
    private readonly Queue<Func<CancellationToken, Task<HttpResponseMessage>>> _queue = new();

    public List<RecordedRequest> Requests { get; } = new();

    public int RequestCount => Requests.Count;

    public void Enqueue(Func<CancellationToken, Task<HttpResponseMessage>> step) => _queue.Enqueue(step);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? Array.Empty<byte>() : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var headers = new Dictionary<string, string>();
        foreach (var h in request.Headers)
        {
            headers[h.Key.ToLowerInvariant()] = string.Join(", ", h.Value);
        }

        if (request.Content != null)
        {
            foreach (var h in request.Content.Headers)
            {
                headers[h.Key.ToLowerInvariant()] = string.Join(", ", h.Value);
            }
        }

        Requests.Add(new RecordedRequest(request.Method.Method, request.RequestUri!, headers, body));
        if (_queue.Count == 0)
        {
            throw new InvalidOperationException("No scripted response for " + request.RequestUri);
        }

        return await _queue.Dequeue()(cancellationToken);
    }
}

internal sealed class Harness : IDisposable
{
    public Harness(PaySafeClient client, FakeHandler server, List<TimeSpan> sleeps)
    {
        Client = client;
        Server = server;
        Sleeps = sleeps;
    }

    public PaySafeClient Client { get; }

    public FakeHandler Server { get; }

    public List<TimeSpan> Sleeps { get; }

    public int RequestCount => Server.RequestCount;

    public TimeSpan TotalSleep => Sleeps.Aggregate(TimeSpan.Zero, (a, b) => a + b);

    public RecordedRequest Request(int index = 0) => Server.Requests[index];

    public static Harness Create(int maxRetries = 4, TimeSpan? timeout = null, Action<PaySafeClientOptions>? configure = null)
    {
        var fake = new FakeHandler();
        var sleeps = new List<TimeSpan>();
        var options = new PaySafeClientOptions
        {
            ApiKey = Fixtures.TestKey,
            BaseUrl = "https://api.test.invalid",
            MaxRetries = maxRetries,
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
            HttpClient = new HttpClient(fake),
            Sleeper = (d, _) =>
            {
                sleeps.Add(d);
                return Task.CompletedTask;
            },
            Random = () => 0.5,
        };
        configure?.Invoke(options);
        return new Harness(new PaySafeClient(options), fake, sleeps);
    }

    public Harness EnqueueJson(int status, JsonNode? body, Dictionary<string, string>? headers = null)
    {
        var bytes = body == null ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(body.ToJsonString());
        return EnqueueBytes(status, bytes, body == null ? null : "application/json", headers);
    }

    public Harness EnqueueJson(int status, string body, Dictionary<string, string>? headers = null) => EnqueueJson(status, JsonNode.Parse(body), headers);

    public Harness EnqueueRaw(int status, string body, Dictionary<string, string>? headers = null) =>
        EnqueueBytes(status, Encoding.UTF8.GetBytes(body), null, headers);

    public Harness EnqueueDisconnect()
    {
        Server.Enqueue(_ => Task.FromException<HttpResponseMessage>(new HttpRequestException("Connection reset by peer")));
        return this;
    }

    public Harness EnqueueHang()
    {
        Server.Enqueue(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("unreachable");
        });
        return this;
    }

    public Harness EnqueueResponse(HttpResponseMessage response)
    {
        Server.Enqueue(_ => Task.FromResult(response));
        return this;
    }

    public void Dispose() => Client.Dispose();

    private Harness EnqueueBytes(int status, byte[] bytes, string? contentType, Dictionary<string, string>? headers)
    {
        var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new ByteArrayContent(bytes) };
        var all = headers ?? new Dictionary<string, string>();
        if (!all.Keys.Any(k => k.Equals("X-Request-ID", StringComparison.OrdinalIgnoreCase)))
        {
            response.Headers.TryAddWithoutValidation("X-Request-ID", Fixtures.RequestId);
        }

        var explicitType = all.FirstOrDefault(kv => kv.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)).Value ?? contentType;
        if (explicitType != null)
        {
            response.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(explicitType);
        }

        foreach (var (k, v) in all)
        {
            if (k.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!response.Headers.TryAddWithoutValidation(k, v))
            {
                response.Content.Headers.TryAddWithoutValidation(k, v);
            }
        }

        return EnqueueResponse(response);
    }
}

/// <summary>Runs only against the real sandbox when PAYSAFE_SECRET_KEY holds a paysafe_test_ key.</summary>
public sealed class SandboxFactAttribute : FactAttribute
{
    public SandboxFactAttribute()
    {
        var key = Environment.GetEnvironmentVariable("PAYSAFE_SECRET_KEY");
        if (key == null || !key.StartsWith("paysafe_test_", StringComparison.Ordinal))
        {
            Skip = "PAYSAFE_SECRET_KEY with a paysafe_test_ key is not set";
        }
    }
}
