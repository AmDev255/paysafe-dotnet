using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PaySafe.Tests;

public class SecurityTests
{
    [Theory]
    [InlineData("../balance")]
    [InlineData("pay_1/cancel")]
    [InlineData("pay_1?limit=1")]
    [InlineData("pay_1#x")]
    [InlineData("pay%2F1")]
    [InlineData("pay 1")]
    [InlineData("pay_1\n")]
    [InlineData("")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task IdsThatCouldChangeThePathAreRejected(string id)
    {
        using var h = Harness.Create();
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Payments.GetAsync(id));
        Assert.Equal(0, h.RequestCount);
    }

    [Fact]
    public async Task IdsAndQueryValuesAreEncoded()
    {
        using var h = Harness.Create()
            .EnqueueJson(200, Fixtures.SuccessOf(Fixtures.Load("getPayment")).Body)
            .EnqueueJson(200, Fixtures.SuccessOf(Fixtures.Load("listPayments")).Body);
        await h.Client.Payments.GetAsync("pay_01J7A9Q0K3M4N5P6R7S8T9V0W1");
        Assert.Equal("/v1/payments/pay_01J7A9Q0K3M4N5P6R7S8T9V0W1", h.Request(0).PathAndQuery);
        await h.Client.Payments.ListAsync(new ListPaymentsParams { Reference = "order&x=1 #2", Limit = 5 });
        Assert.Equal("/v1/payments?limit=5&reference=order%26x%3D1%20%232", h.Request(1).PathAndQuery);
    }

    [Theory]
    [InlineData("abc\r\nX-Injected: 1")]
    [InlineData("abc\nX")]
    [InlineData("abc\0")]
    public async Task HeaderInjectionIsRejected(string value)
    {
        using var h = Harness.Create();
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Balance.GetAsync(new RequestOptions { Headers = new Dictionary<string, string> { ["X-Custom"] = value } }));
        Assert.Equal(0, h.RequestCount);
    }

    [Fact]
    public async Task ProtectedHeadersAndBadIdsAreRejected()
    {
        using var h = Harness.Create();
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Balance.GetAsync(new RequestOptions { IdempotencyKey = "key\r\nX: 1" }));
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Balance.GetAsync(new RequestOptions { RequestId = "bad id" }));
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Balance.GetAsync(new RequestOptions { Headers = new Dictionary<string, string> { ["authorization"] = "Bearer other" } }));
        Assert.Equal(0, h.RequestCount);
    }

    [Theory]
    [InlineData("http://api.paysafe.co.tz")]
    [InlineData("https://user:pass@api.paysafe.co.tz")]
    [InlineData("https://api.paysafe.co.tz/?x=1")]
    [InlineData("https://api.paysafe.co.tz/#x")]
    [InlineData("api.paysafe.co.tz")]
    [InlineData("https://api.paysafe.co.tz\n")]
    [InlineData("ftp://api.paysafe.co.tz")]
    public void UnsafeBaseUrlsAreRejected(string url)
    {
        using var http = new HttpClient(new FakeHandler());
        Assert.Throws<ConfigurationException>(() => new PaySafeClient(new PaySafeClientOptions { ApiKey = Fixtures.TestKey, BaseUrl = url, HttpClient = http }));
    }

    [Fact]
    public void LoopbackAndExplicitInsecureHttpAreAllowed()
    {
        using var http = new HttpClient(new FakeHandler());
        _ = new PaySafeClient(new PaySafeClientOptions { ApiKey = Fixtures.TestKey, BaseUrl = "http://localhost:8088", HttpClient = http });
        _ = new PaySafeClient(new PaySafeClientOptions { ApiKey = Fixtures.TestKey, BaseUrl = "http://api.internal", AllowInsecureHttp = true, HttpClient = http });
        Assert.Throws<ConfigurationException>(() => new PaySafeClient(Fixtures.TestKey + "\n"));
    }

    [Fact]
    public async Task RedirectsAreNeverFollowed()
    {
        using var h = Harness.Create().EnqueueRaw(302, "", new Dictionary<string, string> { ["Location"] = "https://evil.invalid/steal" });
        var e = await Assert.ThrowsAsync<ApiException>(() => h.Client.Balance.GetAsync());
        Assert.Equal("unexpected_redirect", e.Code);
        Assert.Equal(1, h.RequestCount);
    }

    [Fact]
    public async Task ResponsesFromAnotherOriginAreRefused()
    {
        using var h = Harness.Create();
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://evil.invalid/v1/balance"),
        };
        h.EnqueueResponse(response);
        var e = await Assert.ThrowsAsync<ApiException>(() => h.Client.Balance.GetAsync());
        Assert.Equal("unexpected_redirect", e.Code);
    }

    [Fact]
    public async Task OversizedBodiesAndMetadataAreRejectedBeforeSending()
    {
        using var h = Harness.Create();
        var basePayment = new CreatePaymentParams(10000, new CustomerParams("+255712340000"));
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Payments.CreateAsync(basePayment with { Metadata = new JsonObject { ["big"] = new string('b', 70000) } }));
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Payments.CreateAsync(basePayment with { Metadata = new JsonObject { ["x"] = new string('y', 9000) } }));
        Assert.Equal(0, h.RequestCount);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(999L)]
    [InlineData(10_000_001L)]
    [InlineData(-5L)]
    public async Task AmountsAreValidated(long amount)
    {
        using var h = Harness.Create();
        var e = await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Payments.CreateAsync(new CreatePaymentParams(amount, new CustomerParams("+255712340000"))));
        Assert.Equal("amount", e.Param);
    }

    [Theory]
    [InlineData("0712340000")]
    [InlineData("+25571234000")]
    [InlineData("+255 712 340 000")]
    [InlineData("+1255712340000")]
    [InlineData("+255712340000\n")]
    public async Task PhonesAreValidated(string phone)
    {
        using var h = Harness.Create();
        var e = await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Payments.CreateAsync(new CreatePaymentParams(10000, new CustomerParams(phone))));
        Assert.Equal("customer.phone", e.Param);
    }

    [Fact]
    public async Task EnumsUrlsAndCursorsAreValidated()
    {
        using var h = Harness.Create();
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Payments.CreateAsync(new CreatePaymentParams(10000, new CustomerParams("+255712340000")) { Channel = "paypal" }));
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.WebhookEndpoints.CreateAsync(new CreateWebhookEndpointParams("http://merchant.example/hook")));
        await Assert.ThrowsAsync<InvalidRequestException>(() => h.Client.Payments.ListAsync(new ListPaymentsParams { Cursor = new string('c', 201) }));
        Assert.Equal(0, h.RequestCount);
    }

    [Fact]
    public async Task OversizedResponsesAreRefusedWithoutRetry()
    {
        using var h = Harness.Create();
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 0x78 }) };
        response.Content.Headers.ContentLength = 16777217;
        h.EnqueueResponse(response);
        await Assert.ThrowsAsync<ResponseTooLargeException>(() => h.Client.Balance.GetAsync());
        Assert.Equal(1, h.RequestCount);
    }

    [Fact]
    public async Task NonJsonErrorBodiesAreTruncatedAndKeyNeverLeaks()
    {
        using var h = Harness.Create(maxRetries: 0).EnqueueRaw(400, string.Concat(Enumerable.Repeat("<b>", 5000)), new Dictionary<string, string> { ["Content-Type"] = "text/html" });
        var e = await Assert.ThrowsAnyAsync<ApiException>(() => h.Client.Balance.GetAsync());
        Assert.Equal("unknown", e.Code);
        Assert.True(e.Details!["raw"]!.GetValue<string>().Length <= 4096);
        Assert.DoesNotContain(Fixtures.TestKey, e.ToString());
        Assert.DoesNotContain(Fixtures.TestKey, string.Join(";", e.Headers.Select(kv => kv.Key + "=" + kv.Value)));
    }

    [Fact]
    public void WebhookInputSizesAreBounded()
    {
        var v = Fixtures.Load("webhook-vector");
        var secret = v.Str("secret")!;
        var now = v.Long("nowValid")!.Value;
        Assert.False(Webhooks.VerifySignature(secret, Encoding.UTF8.GetBytes(new string('x', 1048577)), v.Str("header"), now: now));
        Assert.False(Webhooks.VerifySignature(secret, Encoding.UTF8.GetBytes(v.Str("body")!), new string('t', 5000), now: now));
    }
}
