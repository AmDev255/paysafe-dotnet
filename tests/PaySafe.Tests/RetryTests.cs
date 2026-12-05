using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace PaySafe.Tests;

public class RetryTests
{
    private static readonly Dictionary<string, Type> Errors = new()
    {
        ["ApiError"] = typeof(ApiException),
        ["ApiConnectionError"] = typeof(ApiConnectionException),
        ["IdempotencyConflictError"] = typeof(IdempotencyConflictException),
        ["ValidationError"] = typeof(ValidationException),
        ["InternalError"] = typeof(InternalException),
        ["ProviderError"] = typeof(ProviderException),
    };

    public static IEnumerable<object[]> Scenarios =>
        Fixtures.Load("retry-scenarios").Arr("scenarios")!.Select(s => new object[] { s!.AsObject().Str("name")! });

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task Scenario(string name)
    {
        var sc = Fixtures.Load("retry-scenarios").Arr("scenarios")!.Select(s => s!.AsObject()).First(s => s.Str("name") == name);
        var op = sc.Str("request")!;
        var f = Fixtures.Load(op);
        var (code, body, headers) = Fixtures.SuccessOf(f);
        var sequence = sc.Arr("sequence")!.Select(s => s!.AsObject()).ToList();
        var hasTimeout = sequence.Any(s => s.Bool("timeout") == true);
        using var h = Harness.Create(timeout: hasTimeout ? TimeSpan.FromMilliseconds(300) : TimeSpan.FromSeconds(30));
        foreach (var step in sequence)
        {
            if (step.Bool("networkError") == true)
            {
                h.EnqueueDisconnect();
            }
            else if (step.Bool("timeout") == true)
            {
                h.EnqueueHang();
            }
            else if (step.ContainsKey("rawBody"))
            {
                h.EnqueueRaw(step.Int("status")!.Value, step.Str("rawBody")!, new Dictionary<string, string> { ["Content-Type"] = "text/html" });
            }
            else if (step.Int("status")!.Value < 300)
            {
                var merged = new Dictionary<string, string>(headers);
                foreach (var (k, v) in Fixtures.HeaderMap(step["headers"]))
                {
                    merged[k] = v;
                }

                h.EnqueueJson(code, body, merged);
            }
            else
            {
                var ec = step.Str("code") ?? "internal_error";
                h.EnqueueJson(step.Int("status")!.Value, $$$"""{"error":{"code":"{{{ec}}}","message":"{{{ec}}}","request_id":"req_x"}}""", Fixtures.HeaderMap(step["headers"]));
            }
        }

        var expect = sc.Obj("expect")!;
        object? result = null;
        PaySafeException? raised = null;
        try
        {
            result = await Call(h.Client, op, f);
        }
        catch (PaySafeException e)
        {
            raised = e;
        }

        var expectedError = expect.Str("error");
        if (expectedError != null)
        {
            Assert.NotNull(raised);
            Assert.True(Errors[expectedError].IsInstanceOfType(raised), $"{name}: got {raised}");
            if (expect.Str("code") is { } expectedCode)
            {
                Assert.Equal(expectedCode, ((ApiException)raised).Code);
            }
        }
        else
        {
            Assert.Null(raised);
        }

        Assert.Equal(expect.Int("attempts"), h.RequestCount);
        if (expect.Bool("sameIdempotencyKey") == true)
        {
            var keys = h.Server.Requests.Select(r => r.Header("Idempotency-Key")).ToHashSet();
            var key = Assert.Single(keys);
            Assert.False(string.IsNullOrEmpty(key));
        }

        if (expect.Int("sleptAtLeastMs") is { } slept)
        {
            Assert.True(h.TotalSleep.TotalMilliseconds >= slept, $"{name}: slept {h.TotalSleep}");
        }

        if (expect.Bool("idempotentReplayed") is { } replayed)
        {
            Assert.Equal(replayed, ((Payment)result!).LastResponse!.IdempotentReplayed);
        }
    }

    [Fact]
    public async Task TimeoutIsDistinguished()
    {
        using var h = Harness.Create(maxRetries: 0, timeout: TimeSpan.FromMilliseconds(300)).EnqueueHang();
        await Assert.ThrowsAsync<ApiTimeoutException>(() => h.Client.Balance.GetAsync());
    }

    [Fact]
    public async Task PerRequestMaxRetriesAndGeneratedKeyReuse()
    {
        using var h = Harness.Create().EnqueueJson(503, """{"error":{"code":"service_unavailable","message":"x","request_id":"r"}}""");
        await Assert.ThrowsAnyAsync<ApiException>(() => h.Client.Payments.CreateAsync(
            new CreatePaymentParams(10000, new CustomerParams("+255712340000")), new RequestOptions { IdempotencyKey = "k-1", MaxRetries = 0 }));
        Assert.Equal(1, h.RequestCount);
        var (code, body, headers) = Fixtures.SuccessOf(Fixtures.Load("createPayment"));
        h.EnqueueJson(500, """{"error":{"code":"internal_error","message":"x","request_id":"r"}}""").EnqueueJson(code, body, headers);
        var p = await h.Client.Payments.CreateAsync(new CreatePaymentParams(10000, new CustomerParams("+255712340000")));
        var key = p.LastResponse!.IdempotencyKey!;
        Assert.Equal(36, key.Length);
        Assert.Equal(key, h.Request(1).Header("Idempotency-Key"));
        Assert.Equal(key, h.Request(2).Header("Idempotency-Key"));
    }

    private static async Task<object?> Call(PaySafeClient c, string op, JsonObject f)
    {
        switch (op)
        {
            case "getBalance":
                return await c.Balance.GetAsync();
            case "getPayment":
                return await c.Payments.GetAsync("pay_01J7A9Q0K3M4N5P6R7S8T9V0W1");
            case "listPayments":
                return await c.Payments.ListAsync();
            case "createPayment":
                return await c.Payments.CreateAsync(Minimal<CreatePaymentParams>(f));
            case "createRefund":
                return await c.Refunds.CreateAsync(Minimal<CreateRefundParams>(f));
            case "createWebhookEndpoint":
                return await c.WebhookEndpoints.CreateAsync(Minimal<CreateWebhookEndpointParams>(f));
            default:
                throw new InvalidOperationException("unsupported operation " + op);
        }
    }

    private static T Minimal<T>(JsonObject f) => f["minimalBody"]!.Deserialize<T>(PaySafeJson.Options)!;
}
