using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace PaySafe.Tests;

public class ContractTests
{
    private const string Id = "pay_01J7A9Q0K3M4N5P6R7S8T9V0W1";
    private const string Key = "order-8812-attempt-1";
    private static readonly RequestOptions Keyed = RequestOptions.WithIdempotencyKey(Key);

    private static readonly Dictionary<string, Func<PaySafeClient, JsonObject, Task<object?>>> Calls = new()
    {
        ["createPayment"] = async (c, f) => await c.Payments.CreateAsync(Body<CreatePaymentParams>(f), Keyed),
        ["listPayments"] = async (c, f) => await c.Payments.ListAsync(new ListPaymentsParams
        {
            Limit = Q(f).Int("limit"),
            Cursor = Q(f).Str("cursor"),
            Status = Q(f).Str("status"),
            Reference = Q(f).Str("reference"),
            CustomerPhone = Q(f).Str("customer_phone"),
            CreatedGte = Q(f).Str("created_gte"),
            CreatedLte = Q(f).Str("created_lte"),
        }),
        ["getPayment"] = async (c, _) => await c.Payments.GetAsync(Id),
        ["cancelPayment"] = async (c, f) => await c.Payments.CancelAsync(Id, f.Obj("body")?.Str("reason"), Keyed),
        ["createPaymentLink"] = async (c, f) => await c.PaymentLinks.CreateAsync(Body<CreatePaymentLinkParams>(f)),
        ["listPaymentLinks"] = async (c, f) => await c.PaymentLinks.ListAsync(new ListPaymentLinksParams { Limit = Q(f).Int("limit"), Cursor = Q(f).Str("cursor"), Status = Q(f).Str("status") }),
        ["getPaymentLink"] = async (c, _) => await c.PaymentLinks.GetAsync(Id),
        ["updatePaymentLink"] = async (c, f) => await c.PaymentLinks.UpdateAsync(Id, Body<UpdatePaymentLinkParams>(f)),
        ["createControlNumber"] = async (c, f) => await c.ControlNumbers.CreateAsync(Body<CreateControlNumberParams>(f)),
        ["listControlNumbers"] = async (c, f) => await c.ControlNumbers.ListAsync(new ListControlNumbersParams
        {
            Limit = Q(f).Int("limit"),
            Cursor = Q(f).Str("cursor"),
            Status = Q(f).Str("status"),
            State = Q(f).Str("state"),
            Batch = Q(f).Str("batch"),
            Customer = Q(f).Str("customer"),
            Q = Q(f).Str("q"),
        }),
        ["getControlNumber"] = async (c, _) => await c.ControlNumbers.GetAsync(Id),
        ["cancelControlNumber"] = async (c, f) => await c.ControlNumbers.CancelAsync(Id, f.Obj("body")!.Str("reason")!),
        ["createRefund"] = async (c, f) => await c.Refunds.CreateAsync(Body<CreateRefundParams>(f), Keyed),
        ["listRefunds"] = async (c, f) => await c.Refunds.ListAsync(new ListRefundsParams { Limit = Q(f).Int("limit"), Cursor = Q(f).Str("cursor"), Payment = Q(f).Str("payment"), Status = Q(f).Str("status") }),
        ["getRefund"] = async (c, _) => await c.Refunds.GetAsync(Id),
        ["getBalance"] = async (c, _) => await c.Balance.GetAsync(),
        ["listTransactions"] = async (c, f) => await c.Balance.TransactionsAsync(new ListParams { Limit = Q(f).Int("limit"), Cursor = Q(f).Str("cursor") }),
        ["listCustomers"] = async (c, f) => await c.Customers.ListAsync(new ListCustomersParams { Limit = Q(f).Int("limit"), Cursor = Q(f).Str("cursor"), Search = Q(f).Str("search") }),
        ["getCustomer"] = async (c, _) => await c.Customers.GetAsync(Id),
        ["createTransfer"] = async (c, f) => await c.Transfers.CreateAsync(Body<CreateTransferParams>(f), Keyed),
        ["listTransfers"] = async (c, f) => await c.Transfers.ListAsync(new ListParams { Limit = Q(f).Int("limit"), Cursor = Q(f).Str("cursor") }),
        ["getTransfer"] = async (c, _) => await c.Transfers.GetAsync(Id),
        ["listWebhookEndpoints"] = async (c, _) => await c.WebhookEndpoints.ListAsync(),
        ["createWebhookEndpoint"] = async (c, f) => await c.WebhookEndpoints.CreateAsync(Body<CreateWebhookEndpointParams>(f)),
        ["getWebhookEndpoint"] = async (c, _) => await c.WebhookEndpoints.GetAsync(Id),
        ["updateWebhookEndpoint"] = async (c, f) => await c.WebhookEndpoints.UpdateAsync(Id, Body<UpdateWebhookEndpointParams>(f)),
        ["deleteWebhookEndpoint"] = async (c, _) =>
        {
            await c.WebhookEndpoints.DeleteAsync(Id);
            return null;
        },
        ["listEvents"] = async (c, f) => await c.Events.ListAsync(new ListEventsParams
        {
            Limit = Q(f).Int("limit"),
            Cursor = Q(f).Str("cursor"),
            Type = Q(f).Str("type"),
            From = Q(f).Str("from"),
            To = Q(f).Str("to"),
            ResourceId = Q(f).Str("resourceId"),
        }),
        ["getEvent"] = async (c, _) => await c.Events.GetAsync(Id),
    };

    public static IEnumerable<object[]> Operations =>
        Fixtures.Load("index").Arr("operations")!.Select(o => new object[] { o!.AsObject().Str("operationId")! });

    [Fact]
    public void EveryOperationHasACall()
    {
        var expected = Operations.Select(o => (string)o[0]).OrderBy(x => x).ToArray();
        Assert.Equal(expected, Calls.Keys.OrderBy(x => x).ToArray());
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task RequestMatchesFixtureAndSuccessParses(string op)
    {
        var f = Fixtures.Load(op);
        var (code, body, headers) = Fixtures.SuccessOf(f);
        using var h = Harness.Create().EnqueueJson(code, body, headers);
        var result = await Calls[op](h.Client, f);
        var req = h.Request();
        Assert.Equal(f.Str("method"), req.Method);
        Assert.Equal(f.Str("resolvedPath"), req.Path);
        var want = Q(f).Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => kv.Value!.AsValue().ToString());
        Assert.Equal(want, ParseQuery(req.Uri.Query));
        Assert.Equal("Bearer " + Fixtures.TestKey, req.Header("Authorization"));
        if (f.Obj("headers")!.ContainsKey("Idempotency-Key"))
        {
            Assert.Equal(Key, req.Header("Idempotency-Key"));
        }
        else
        {
            Assert.Null(req.Header("Idempotency-Key"));
        }

        var fixtureBody = f["body"];
        if (fixtureBody != null)
        {
            Assert.StartsWith("application/json", req.Header("Content-Type"));
            Assert.True(JsonNode.DeepEquals(fixtureBody, JsonNode.Parse(req.BodyText)), $"{op} body: {req.BodyText}");
        }
        else
        {
            Assert.Empty(req.Body);
        }

        if (body == null)
        {
            Assert.Null(result);
            return;
        }

        var obj = body.AsObject();
        if (obj.Str("object") == "list" && op != "listWebhookEndpoints")
        {
            var count = (int)result!.GetType().GetProperty("Count")!.GetValue(result)!;
            var hasMore = (bool)result.GetType().GetProperty("HasMore")!.GetValue(result)!;
            Assert.Equal(obj.Arr("data")!.Count, count);
            Assert.Equal(obj.Bool("has_more"), hasMore);
        }
        else if (op == "listWebhookEndpoints")
        {
            Assert.Equal(obj.Arr("data")!.Count, ((IReadOnlyList<WebhookEndpoint>)result!).Count);
        }
        else
        {
            var model = Assert.IsAssignableFrom<PaySafeObject>(result);
            Assert.Equal(Fixtures.RequestId, model.LastResponse?.RequestId);
            var back = JsonNode.Parse(JsonSerializer.Serialize(result, result!.GetType(), PaySafeJson.Options))!.AsObject();
            foreach (var (k, v) in obj)
            {
                if (k is "entries" or "deliveries")
                {
                    continue;
                }

                var got = back[k];
                if (v == null && got == null)
                {
                    continue;
                }

                Assert.True(JsonNode.DeepEquals(v, got), $"{op} field {k}: expected {v?.ToJsonString()} got {got?.ToJsonString()}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task EveryDocumentedErrorRaisesTheMappedException(string op)
    {
        var f = Fixtures.Load(op);
        foreach (var (code, r) in f.Obj("responses")!)
        {
            if (code.StartsWith('2'))
            {
                continue;
            }

            var status = int.Parse(code.Split('_')[0]);
            var response = r!.AsObject();
            using var h = Harness.Create(maxRetries: 0).EnqueueJson(status, response["body"], Fixtures.HeaderMap(response["headers"]));
            var e = await Assert.ThrowsAnyAsync<ApiException>(() => Calls[op](h.Client, f));
            Assert.Equal(status, e.Status);
            Assert.Equal(response.Str("code"), e.Code);
            Assert.Equal(response.Obj("body")!.Obj("error")!.Str("request_id"), e.RequestId);
            var retryAfter = response.Obj("headers")?.Str("Retry-After");
            if (retryAfter != null)
            {
                Assert.Equal(int.Parse(retryAfter), e.RetryAfter);
            }

            Assert.NotEmpty(e.Headers);
        }
    }

    private static T Body<T>(JsonObject f) => f["body"]!.Deserialize<T>(PaySafeJson.Options)!;

    private static JsonObject Q(JsonObject f) => f["query"]!.AsObject();

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>();
        if (query.Length <= 1)
        {
            return result;
        }

        foreach (var pair in query[1..].Split('&'))
        {
            var eq = pair.IndexOf('=');
            result[Uri.UnescapeDataString(pair[..eq])] = Uri.UnescapeDataString(pair[(eq + 1)..]);
        }

        return result;
    }
}
