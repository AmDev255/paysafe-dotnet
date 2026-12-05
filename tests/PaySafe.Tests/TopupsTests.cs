using System.Text.Json.Nodes;
using Xunit;

namespace PaySafe.Tests;

public class TopupsTests
{
    private const string Id = "pay_01KD7Q2M8XN4T6R9V3B5C7E1FH";

    private static JsonObject Topup(string id = Id) => new()
    {
        ["id"] = id,
        ["object"] = "topup",
        ["status"] = "created",
        ["amount"] = 500000,
        ["currency"] = "TZS",
        ["fee"] = null,
        ["net"] = null,
        ["phone"] = "+255712345000",
        ["prompt"] = false,
        ["checkout"] = null,
        ["reference"] = "FLOAT-DEC-03",
        ["description"] = "Balance top-up",
        ["failure"] = null,
        ["livemode"] = false,
        ["expires_at"] = "2026-12-03T10:30:00.000Z",
        ["succeeded_at"] = null,
        ["created_at"] = "2026-12-03T10:00:00.000Z",
        ["updated_at"] = "2026-12-03T10:00:00.000Z",
    };

    private static JsonObject List(IEnumerable<JsonObject> items, bool hasMore, string? cursor) => new()
    {
        ["object"] = "list",
        ["data"] = new JsonArray(items.Select(i => (JsonNode)i.DeepClone()).ToArray()),
        ["has_more"] = hasMore,
        ["next_cursor"] = cursor,
    };

    [Fact]
    public async Task CreateSendsDocumentedRequest()
    {
        using var h = Harness.Create().EnqueueJson(202, Topup());
        var topup = await h.Client.Topups.CreateAsync(
            new CreateTopupParams(500000, "+255712345000") { Prompt = false, Reference = "FLOAT-DEC-03" },
            new RequestOptions { IdempotencyKey = "topup-1" });
        var req = h.Request();
        Assert.Equal("POST", req.Method);
        Assert.Equal("/v1/topups", req.Path);
        Assert.Equal("topup-1", req.Header("Idempotency-Key"));
        var sent = JsonNode.Parse(req.BodyText)!.AsObject();
        Assert.Equal(new[] { "amount", "phone", "prompt", "reference" }, sent.Select(kv => kv.Key).OrderBy(k => k).ToArray());
        Assert.Equal(500000, sent.Long("amount"));
        Assert.Equal("+255712345000", sent.Str("phone"));
        Assert.False(sent.Bool("prompt"));
        Assert.Equal(Id, topup.Id);
        Assert.Equal("topup", topup.Object);
        Assert.Null(topup.Checkout);
        Assert.Null(topup.Fee);
        Assert.False(topup.Prompt);
        Assert.NotNull(topup.LastResponse);
    }

    [Fact]
    public async Task CreateGeneratesKeyAndOmitsPrompt()
    {
        using var h = Harness.Create().EnqueueJson(202, Topup());
        await h.Client.Topups.CreateAsync(new CreateTopupParams(5000, "+255712345000"));
        Assert.False(string.IsNullOrEmpty(h.Request().Header("Idempotency-Key")));
        Assert.False(JsonNode.Parse(h.Request().BodyText)!.AsObject().ContainsKey("prompt"));
    }

    public static IEnumerable<object[]> InvalidParams()
    {
        yield return new object[] { new CreateTopupParams(999, "+255712345000") };
        yield return new object[] { new CreateTopupParams(10_000_001, "+255712345000") };
        yield return new object[] { new CreateTopupParams(5000, "0712345000") };
        yield return new object[] { new CreateTopupParams(5000, "+255712345000") { Currency = "USD" } };
        yield return new object[] { new CreateTopupParams(5000, "+255712345000") { Reference = new string('x', 121) } };
        yield return new object[] { new CreateTopupParams(5000, "+255712345000") { Description = new string('x', 256) } };
        yield return new object[] { new CreateTopupParams(5000, "+255712345000") { ExpiresIn = 59 } };
        yield return new object[] { new CreateTopupParams(5000, "+255712345000") { ExpiresIn = 86401 } };
    }

    [Theory]
    [MemberData(nameof(InvalidParams))]
    public async Task CreateValidatesBeforeSending(CreateTopupParams parameters)
    {
        using var h = Harness.Create();
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Topups.CreateAsync(parameters));
        Assert.Equal(0, h.RequestCount);
    }

    [Fact]
    public async Task GetExposesCheckout()
    {
        var body = Topup();
        body["status"] = "requires_action";
        body["checkout"] = new JsonObject { ["pay_token"] = "80008000", ["qr"] = "000201010212", ["url"] = null };
        using var h = Harness.Create().EnqueueJson(200, body);
        var topup = await h.Client.Topups.GetAsync(Id);
        var req = h.Request();
        Assert.Equal("GET", req.Method);
        Assert.Equal("/v1/topups/" + Id, req.Path);
        Assert.Null(req.Header("Idempotency-Key"));
        Assert.Equal("80008000", topup.Checkout!.PayToken);
        Assert.Null(topup.Checkout.Url);
        Assert.False(topup.IsTerminal);
    }

    [Fact]
    public async Task GetRejectsBadId()
    {
        using var h = Harness.Create();
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Topups.GetAsync("../payments"));
        Assert.Equal(0, h.RequestCount);
    }

    [Fact]
    public async Task ListAutoPagesWithSameLimit()
    {
        using var h = Harness.Create()
            .EnqueueJson(200, List(new[] { Topup("pay_1") }, true, "c2"))
            .EnqueueJson(200, List(new[] { Topup("pay_2") }, false, null));
        var page = await h.Client.Topups.ListAsync(new ListParams { Limit = 1 });
        var ids = new List<string>();
        await foreach (var t in page.AutoPagingAsync())
        {
            ids.Add(t.Id);
        }

        Assert.Equal(new[] { "pay_1", "pay_2" }, ids);
        Assert.Equal("/v1/topups?limit=1", h.Request(0).PathAndQuery);
        Assert.Equal("/v1/topups?limit=1&cursor=c2", h.Request(1).PathAndQuery);
    }
}
