using System.Text;
using Xunit;

namespace PaySafe.Tests;

/// <summary>Runs against the real sandbox when PAYSAFE_SECRET_KEY holds a paysafe_test_ key. Never uses a live key.</summary>
public class IntegrationTests
{
    private static PaySafeClient NewClient()
    {
        var client = new PaySafeClient();
        Assert.Equal(PaySafeEnvironment.Test, client.Environment);
        return client;
    }

    private static string Token() => Guid.NewGuid().ToString("N")[..8];

    [SandboxFact]
    public async Task BalanceAndTransactions()
    {
        using var client = NewClient();
        var b = await client.Balance.GetAsync();
        Assert.False(b.Livemode);
        Assert.NotNull(b.LastResponse?.RequestId);
        Assert.True((await client.Balance.TransactionsAsync(new ListParams { Limit = 5 })).Count <= 5);
    }

    [SandboxFact]
    public async Task PaymentLifecycle()
    {
        using var client = NewClient();
        var p = await client.Payments.CreateAsync(new CreatePaymentParams(10000, new CustomerParams("+255712340000")) { Reference = "sdk-dotnet-" + Token() });
        Assert.Equal(202, p.LastResponse?.Status);
        var done = await client.Payments.WaitForTerminalAsync(p.Id, new WaitOptions { Timeout = TimeSpan.FromSeconds(60) });
        Assert.Equal("succeeded", done.Status);
        var declined = await client.Payments.CreateAsync(new CreatePaymentParams(10000, new CustomerParams("+255712341111")));
        var failed = await client.Payments.WaitForTerminalAsync(declined.Id, new WaitOptions { Timeout = TimeSpan.FromSeconds(60) });
        Assert.Equal("failed", failed.Status);
        Assert.Equal("customer_declined", failed.Failure?.Code);
        Assert.NotEmpty(await client.Payments.ListAsync(new ListPaymentsParams { Limit = 3 }));
        Assert.Equal(p.Id, (await client.Payments.GetAsync(p.Id)).Id);
        await Assert.ThrowsAsync<InvalidStateException>(() => client.Payments.CancelAsync(p.Id));
    }

    [SandboxFact]
    public async Task ValidationAndNotFound()
    {
        using var client = NewClient();
        await Assert.ThrowsAsync<ValidationException>(() => client.RequestAsync("POST", "/v1/payments", body: Encoding.UTF8.GetBytes("{\"amount\":5}"), options: RequestOptions.WithIdempotencyKey("sdk-dotnet-bad-" + Token())));
        await Assert.ThrowsAsync<NotFoundException>(() => client.Payments.GetAsync("pay_00000000000000000000000000"));
    }

    [SandboxFact]
    public async Task WebhookEndpointRoundTrip()
    {
        using var client = NewClient();
        var created = await client.WebhookEndpoints.CreateAsync(new CreateWebhookEndpointParams("https://example.com/paysafe/" + Token()) { Events = new[] { "payment.succeeded" } });
        Assert.StartsWith("paysafe_webhook_", created.Secret);
        Assert.Equal("DISABLED", (await client.WebhookEndpoints.UpdateAsync(created.Id, new UpdateWebhookEndpointParams { Status = "DISABLED" })).Status);
        Assert.Contains(await client.WebhookEndpoints.ListAsync(), e => e.Id == created.Id);
        await client.WebhookEndpoints.DeleteAsync(created.Id);
        await Assert.ThrowsAsync<NotFoundException>(() => client.WebhookEndpoints.GetAsync(created.Id));
    }

    [SandboxFact]
    public async Task EventsAndCustomers()
    {
        using var client = NewClient();
        foreach (var e in await client.Events.ListAsync(new ListEventsParams { Limit = 2 }))
        {
            Assert.Equal(e.Id, (await client.Events.GetAsync(e.Id)).Id);
        }

        foreach (var c in await client.Customers.ListAsync(new ListCustomersParams { Limit = 2 }))
        {
            Assert.Equal(c.Id, (await client.Customers.GetAsync(c.Id)).Id);
        }
    }
}
