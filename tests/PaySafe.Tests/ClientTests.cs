using System.Text.Json;
using Xunit;

namespace PaySafe.Tests;

public class ClientTests
{
    private readonly System.Text.Json.Nodes.JsonNode _balance = Fixtures.SuccessOf(Fixtures.Load("getBalance")).Body!;

    [Fact]
    public void EnvironmentFromKeyPrefix()
    {
        using var http = new HttpClient(new FakeHandler());
        Assert.Equal(PaySafeEnvironment.Test, new PaySafeClient(new PaySafeClientOptions { ApiKey = Fixtures.TestKey, HttpClient = http }).Environment);
        Assert.Equal(PaySafeEnvironment.Live, new PaySafeClient(new PaySafeClientOptions { ApiKey = "paysafe_live_9f2Kx7Qm3Rt8Vw2Yz5Ab1Cd4Ef6Gh9Jk", HttpClient = http }).Environment);
        Assert.Throws<ConfigurationException>(() => new PaySafeClient("sk_test_abc"));
    }

    [Fact]
    public async Task StandardHeaders()
    {
        using var h = Harness.Create().EnqueueJson(200, _balance);
        await h.Client.Balance.GetAsync();
        var req = h.Request();
        Assert.Equal("Bearer " + Fixtures.TestKey, req.Header("Authorization"));
        Assert.Equal("application/json", req.Header("Accept"));
        Assert.StartsWith("paysafe-dotnet/" + PaySafeClient.Version, req.Header("User-Agent"));
        Assert.Null(req.Header("Content-Type"));
        Assert.Equal("/v1/balance", req.PathAndQuery);
    }

    [Fact]
    public async Task ApiVersionHeader()
    {
        using var h = Harness.Create(configure: o => o.ApiVersion = "2026-09-07").EnqueueJson(200, _balance);
        await h.Client.Balance.GetAsync();
        Assert.Equal("2026-09-07", h.Request().Header("PaySafe-Version"));
    }

    [Fact]
    public async Task ResponseMetadataOnModels()
    {
        using var h = Harness.Create().EnqueueJson(200, _balance, new Dictionary<string, string>
        {
            ["X-RateLimit-Limit"] = "50",
            ["X-RateLimit-Remaining"] = "49",
            ["X-RateLimit-Reset"] = "1788775205",
        });
        var b = await h.Client.Balance.GetAsync();
        Assert.NotNull(b.LastResponse);
        Assert.Equal(200, b.LastResponse.Status);
        Assert.Equal(Fixtures.RequestId, b.LastResponse.RequestId);
        Assert.Equal(49L, b.LastResponse.RateLimit?.Remaining);
        Assert.False(b.LastResponse.IdempotentReplayed);
        Assert.DoesNotContain("lastResponse", JsonSerializer.Serialize(b, PaySafeJson.Options), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LowLevelRequest()
    {
        using var h = Harness.Create().EnqueueJson(200, _balance);
        var r = await h.Client.RequestAsync("get", "v1/balance");
        Assert.Equal(200, r.Status);
        Assert.Equal("/v1/balance", h.Request().PathAndQuery);
    }

    [Fact]
    public async Task LoggerRecordsWithoutSecrets()
    {
        var records = new List<LogRecord>();
        using var h = Harness.Create(configure: o => o.Logger = records.Add).EnqueueJson(200, _balance);
        await h.Client.Balance.GetAsync();
        var record = Assert.Single(records);
        Assert.Equal("GET", record.Method);
        Assert.Equal("/v1/balance", record.Path);
        Assert.Equal(200, record.Status);
        Assert.DoesNotContain(Fixtures.TestKey, record.ToString());
    }

    [Fact]
    public async Task CallerCancellationIsNotATimeout()
    {
        using var h = Harness.Create().EnqueueHang();
        using var cts = new CancellationTokenSource();
        var task = h.Client.Balance.GetAsync(cancellationToken: cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }
}
