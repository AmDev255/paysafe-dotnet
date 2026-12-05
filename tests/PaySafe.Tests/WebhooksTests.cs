using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PaySafe.Tests;

public class WebhooksTests
{
    private readonly JsonObject _v = Fixtures.Load("webhook-vector");
    private readonly string _secret;
    private readonly byte[] _body;
    private readonly byte[] _tampered;
    private readonly string _header;
    private readonly long _now;
    private readonly long _ts;

    public WebhooksTests()
    {
        _secret = _v.Str("secret")!;
        _body = Encoding.UTF8.GetBytes(_v.Str("body")!);
        _tampered = Encoding.UTF8.GetBytes(_v.Str("tamperedBody")!);
        _header = _v.Str("header")!;
        _now = _v.Long("nowValid")!.Value;
        _ts = _v.Long("timestamp")!.Value;
    }

    [Fact]
    public void DocumentedVectorVerifies()
    {
        Assert.True(Webhooks.VerifySignature(_secret, _body, _header, now: _now));
        var legacy = $"t={_ts},v1={_v.Obj("legacy")!.Str("signature")}";
        Assert.True(Webhooks.VerifySignature(_v.Obj("legacy")!.Str("secret")!, _body, legacy, now: _now));
        Assert.False(Webhooks.VerifySignature(_secret, _body, legacy, now: _now));
    }

    [Fact]
    public void RejectsBadInputs()
    {
        var sig = _v.Str("signature");
        Assert.False(Webhooks.VerifySignature("paysafe_webhook_test_wrong", _body, _header, now: _now));
        Assert.False(Webhooks.VerifySignature(_secret, _tampered, _header, now: _now));
        Assert.False(Webhooks.VerifySignature(_secret, _body, null, now: _now));
        Assert.False(Webhooks.VerifySignature(_secret, _body, "", now: _now));
        Assert.False(Webhooks.VerifySignature(_secret, _body, $"v1={sig}", now: _now));
        Assert.False(Webhooks.VerifySignature(_secret, _body, $"t=abc,v1={sig}", now: _now));
        Assert.False(Webhooks.VerifySignature(_secret, _body, $"t={_ts}", now: _now));
        Assert.False(Webhooks.VerifySignature(_secret, _body, _header, now: _v.Long("nowExpired")!.Value));
        Assert.False(Webhooks.VerifySignature(_secret, _body, _header, now: _v.Long("nowFuture")!.Value));
        Assert.True(Webhooks.VerifySignature(_secret, _body, _header, tolerance: 1000, now: _v.Long("nowExpired")!.Value));
    }

    [Fact]
    public void RotationAndSecretLists()
    {
        Assert.True(Webhooks.VerifySignature(_secret, _body, _v.Obj("rotation")!.Str("header"), now: _now));
        var second = $"t={_ts},v1={_v.Obj("secondSecret")!.Str("signature")}";
        Assert.True(Webhooks.VerifySignature(new[] { _secret, _v.Obj("secondSecret")!.Str("secret")! }, _body, second, now: _now));
        Assert.False(Webhooks.VerifySignature(_secret, _body, second, now: _now));
    }

    [Fact]
    public void ConstructEventReturnsTypedEvent()
    {
        var e = Webhooks.ConstructEvent(_secret, _body, _header, now: _now);
        Assert.Equal("evt_01J7A9R5VKM4N5P6R7S8T9V0B6", e.Id);
        Assert.Equal("payment.succeeded", e.Type);
        Assert.False(e.Livemode);
        var payment = e.Payment();
        Assert.NotNull(payment);
        Assert.Equal("pay_01J7A9Q0K3M4N5P6R7S8T9V0W1", payment.Id);
        Assert.Equal("succeeded", payment.Status);
        Assert.Null(e.Refund());
    }

    [Fact]
    public void ConstructEventThrowsWithReasonAndWithoutSecret()
    {
        var mismatch = Assert.Throws<SignatureVerificationException>(() => Webhooks.ConstructEvent(_secret, _tampered, _header, now: _now));
        Assert.Equal(SignatureVerificationException.SignatureMismatch, mismatch.Reason);
        Assert.DoesNotContain(_secret, mismatch.Message);
        Assert.DoesNotContain(_v.Str("signature")!, mismatch.Message);
        var expired = Assert.Throws<SignatureVerificationException>(() => Webhooks.ConstructEvent(_secret, _body, _header, now: _v.Long("nowExpired")!.Value));
        Assert.Equal(SignatureVerificationException.TimestampOutsideTolerance, expired.Reason);
        var list = Encoding.UTF8.GetBytes("[1,2,3]");
        var payload = Assert.Throws<SignatureVerificationException>(() => Webhooks.ConstructEvent(_secret, list, Webhooks.Sign(_secret, list, _ts), now: _now));
        Assert.Equal(SignatureVerificationException.InvalidPayload, payload.Reason);
        Assert.Equal(_header, Webhooks.Sign(_secret, _body, _ts));
    }
}
