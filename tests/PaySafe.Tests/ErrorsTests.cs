using Xunit;

namespace PaySafe.Tests;

public class ErrorsTests
{
    public static IEnumerable<object[]> Cases => new List<object[]>
    {
        new object[] { 400, "validation_error", typeof(ValidationException), false },
        new object[] { 401, "authentication_error", typeof(AuthenticationException), false },
        new object[] { 403, "permission_error", typeof(PermissionException), false },
        new object[] { 403, "feature_disabled", typeof(FeatureDisabledException), false },
        new object[] { 404, "not_found", typeof(NotFoundException), false },
        new object[] { 402, "insufficient_funds", typeof(InsufficientFundsException), false },
        new object[] { 409, "conflict", typeof(ConflictException), false },
        new object[] { 409, "idempotency_conflict", typeof(IdempotencyConflictException), false },
        new object[] { 409, "idempotency_in_progress", typeof(IdempotencyInProgressException), true },
        new object[] { 409, "invalid_state", typeof(InvalidStateException), false },
        new object[] { 429, "rate_limited", typeof(RateLimitException), true },
        new object[] { 502, "provider_error", typeof(ProviderException), false },
        new object[] { 503, "provider_unavailable", typeof(ProviderUnavailableException), true },
        new object[] { 503, "service_unavailable", typeof(ServiceUnavailableException), true },
        new object[] { 500, "internal_error", typeof(InternalException), true },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task EveryDocumentedCodeMapsToItsClass(int status, string code, Type type, bool retryable)
    {
        using var h = Harness.Create(maxRetries: 0).EnqueueJson(
            status,
            $$$"""{"error":{"code":"{{{code}}}","message":"m","request_id":"req_1","param":"amount","details":{"scope":"api:key"},"doc_url":"https://paysafe.co.tz/docs/errors#{{{code}}}"}}""",
            new Dictionary<string, string> { ["Retry-After"] = "3" });
        var e = await Assert.ThrowsAnyAsync<ApiException>(() => h.Client.Balance.GetAsync());
        Assert.IsType(type, e);
        Assert.Equal(status, e.Status);
        Assert.Equal(code, e.Code);
        Assert.Equal("req_1", e.RequestId);
        Assert.Equal("amount", e.Param);
        Assert.Equal("api:key", e.Details!["scope"]!.GetValue<string>());
        Assert.Equal(3, e.RetryAfter);
        Assert.Equal(retryable, e.IsRetryable);
        Assert.Contains(code, e.ToString());
    }

    [Fact]
    public async Task UnknownCodeFallsBackToStatus()
    {
        using var h = Harness.Create(maxRetries: 0)
            .EnqueueJson(404, """{"error":{"code":"brand_new","message":"x","request_id":"r"}}""")
            .EnqueueJson(418, """{"error":{"code":"teapot","message":"x","request_id":"r"}}""")
            .EnqueueRaw(500, "oops", new Dictionary<string, string> { ["X-Request-ID"] = "req_h" });
        var a = await Assert.ThrowsAsync<NotFoundException>(() => h.Client.Balance.GetAsync());
        Assert.Equal("brand_new", a.Code);
        var b = await Assert.ThrowsAnyAsync<ApiException>(() => h.Client.Balance.GetAsync());
        Assert.Equal(typeof(ApiException), b.GetType());
        var c = await Assert.ThrowsAsync<InternalException>(() => h.Client.Balance.GetAsync());
        Assert.Equal("req_h", c.RequestId);
        Assert.Equal("unknown", c.Code);
    }

    [Fact]
    public async Task HelpersOnSpecificErrors()
    {
        using var h = Harness.Create(maxRetries: 0)
            .EnqueueJson(403, """{"error":{"code":"permission_error","message":"x","request_id":"r","details":{"code":"ip_not_allowed","ip":"2a02::1"}}}""")
            .EnqueueJson(402, """{"error":{"code":"insufficient_funds","message":"x","request_id":"r","details":{"available":10,"requested":20}}}""");
        var p = await Assert.ThrowsAsync<PermissionException>(() => h.Client.Balance.GetAsync());
        Assert.True(p.IsIpNotAllowed);
        Assert.Equal("2a02::1", p.ObservedIp);
        var f = await Assert.ThrowsAsync<InsufficientFundsException>(() => h.Client.Balance.GetAsync());
        Assert.Equal(10L, f.Available);
        Assert.Equal(20L, f.Requested);
    }
}
