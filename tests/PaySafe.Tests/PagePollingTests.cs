using System.Text.Json.Nodes;
using Xunit;

namespace PaySafe.Tests;

public class PagePollingTests
{
    private readonly JsonObject _payment = Fixtures.SuccessOf(Fixtures.Load("getPayment")).Body!.AsObject();

    private static JsonObject With(JsonObject source, string field, string value)
    {
        var copy = source.DeepClone().AsObject();
        copy[field] = value;
        return copy;
    }

    private static JsonObject List(IEnumerable<JsonObject> items, bool hasMore, string? cursor) => new()
    {
        ["object"] = "list",
        ["data"] = new JsonArray(items.Select(i => (JsonNode)i.DeepClone()).ToArray()),
        ["has_more"] = hasMore,
        ["next_cursor"] = cursor,
    };

    [Fact]
    public async Task AutoPagingKeepsFilters()
    {
        using var h = Harness.Create()
            .EnqueueJson(200, List(new[] { With(_payment, "id", "pay_1"), With(_payment, "id", "pay_2") }, true, "c2"))
            .EnqueueJson(200, List(new[] { With(_payment, "id", "pay_3") }, false, null));
        var page = await h.Client.Payments.ListAsync(new ListPaymentsParams { Status = "succeeded", Limit = 2 });
        Assert.Equal(2, page.Count);
        Assert.True(page.HasMore);
        var ids = new List<string>();
        await foreach (var p in page.AutoPagingAsync())
        {
            ids.Add(p.Id);
        }

        Assert.Equal(new[] { "pay_1", "pay_2", "pay_3" }, ids);
        Assert.Equal(2, h.RequestCount);
        Assert.Equal("/v1/payments?limit=2&cursor=c2&status=succeeded", h.Request(1).PathAndQuery);
    }

    [Fact]
    public async Task LastPageHasNoNext()
    {
        using var h = Harness.Create().EnqueueJson(200, List(Array.Empty<JsonObject>(), false, null));
        var page = await h.Client.Customers.ListAsync();
        Assert.Null(await page.NextPageAsync());
        Assert.Empty(page);
    }

    [Fact]
    public async Task WaitForTerminalReportsUpdates()
    {
        using var h = Harness.Create();
        foreach (var s in new[] { "pending", "processing", "processing", "succeeded" })
        {
            h.EnqueueJson(200, With(_payment, "status", s));
        }

        var seen = new List<string>();
        var p = await h.Client.Payments.WaitForTerminalAsync("pay_01J7A9Q0K3M4N5P6R7S8T9V0W1", new WaitOptions { OnUpdate = seen.Add });
        Assert.Equal("succeeded", p.Status);
        Assert.True(p.IsSuccessful);
        Assert.Equal(new[] { "pending", "processing", "succeeded" }, seen);
        Assert.Equal(new[] { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2) }, h.Sleeps);
    }

    [Fact]
    public async Task WaitTimesOutWithLastObject()
    {
        using var h = Harness.Create();
        for (var i = 0; i < 4; i++)
        {
            h.EnqueueJson(200, With(_payment, "status", "processing"));
        }

        var e = await Assert.ThrowsAsync<PollingTimeoutException>(() => h.Client.Payments.WaitForTerminalAsync(
            "pay_01J7A9Q0K3M4N5P6R7S8T9V0W1", new WaitOptions { Interval = TimeSpan.FromSeconds(2), Timeout = TimeSpan.FromSeconds(6) }));
        Assert.Equal("processing", ((Payment)e.LastSeen!).Status);
        Assert.Equal(4, h.RequestCount);
    }

    [Fact]
    public async Task WaitCanBeCancelled()
    {
        using var h = Harness.Create().EnqueueJson(200, With(Fixtures.SuccessOf(Fixtures.Load("getRefund")).Body!.AsObject(), "status", "pending"));
        await Assert.ThrowsAsync<PollingTimeoutException>(() => h.Client.Refunds.WaitForTerminalAsync("rfd_01J7A9Q0K3M4N5P6R7S8T9V0W1", new WaitOptions { ShouldStop = () => true }));
    }

    [Fact]
    public async Task WaitSlowsDownAfterThirtySeconds()
    {
        using var h = Harness.Create();
        var transfer = Fixtures.SuccessOf(Fixtures.Load("getTransfer")).Body!.AsObject();
        for (var i = 0; i < 20; i++)
        {
            h.EnqueueJson(200, With(transfer, "status", "in_review"));
        }

        h.EnqueueJson(200, With(transfer, "status", "completed"));
        await h.Client.Transfers.WaitForTerminalAsync("trf_01J7A9Q0K3M4N5P6R7S8T9V0W1");
        Assert.Equal(TimeSpan.FromSeconds(2), h.Sleeps.First());
        Assert.Equal(TimeSpan.FromSeconds(5), h.Sleeps.Last());
    }
}
