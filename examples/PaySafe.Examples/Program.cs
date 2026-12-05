using System.Text;
using System.Text.Json.Nodes;
using PaySafe;

// Runnable examples: `dotnet run --project examples/PaySafe.Examples -- <name> [args]`. Each one reads PAYSAFE_SECRET_KEY.
var name = args.Length > 0 ? args[0] : "auth";
var rest = args.Skip(1).ToArray();
switch (name)
{
    case "auth":
        await Examples.Auth();
        break;
    case "create-payment":
        await Examples.CreatePayment(rest.Length > 0 ? rest[0] : "+255712340000");
        break;
    case "get-payment":
        await Examples.GetPayment(rest[0]);
        break;
    case "list-payments":
        await Examples.ListPayments();
        break;
    case "refund":
        await Examples.Refund(rest[0], rest.Length > 1 ? long.Parse(rest[1]) : null);
        break;
    case "payment-link":
        await Examples.PaymentLink();
        break;
    case "control-number":
        await Examples.ControlNumber();
        break;
    case "transfer":
        await Examples.Transfer(rest[0]);
        break;
    case "webhook-endpoints":
        await Examples.WebhookEndpoints(rest[0]);
        break;
    case "events":
        await Examples.Events();
        break;
    case "customers-and-balance":
        await Examples.CustomersAndBalance();
        break;
    case "verify-webhook":
        Examples.VerifyWebhookSelfTest();
        break;
    default:
        Console.Error.WriteLine("unknown example " + name);
        return 1;
}

return 0;

internal static class Examples
{
    /// <summary>Proves the key works with a read-only call and prints the rate-limit budget.</summary>
    public static async Task Auth()
    {
        try
        {
            using var client = new PaySafeClient();
            var balance = await client.Balance.GetAsync();
            Console.WriteLine($"Environment : {client.Environment}");
            Console.WriteLine($"Available   : TZS {balance.AvailableAmount()}");
            Console.WriteLine($"Pending     : TZS {balance.PendingAmount()}");
            Console.WriteLine($"Rate limit  : {balance.LastResponse?.RateLimit?.Remaining?.ToString() ?? "?"} remaining of {balance.LastResponse?.RateLimit?.Limit?.ToString() ?? "?"}");
            Console.WriteLine($"Request id  : {balance.LastResponse?.RequestId}");
        }
        catch (ApiException e)
        {
            Console.Error.WriteLine("API error " + e);
        }
    }

    /// <summary>Creates a TZS 10,000 payment with a persisted idempotency key, then polls until it is terminal.</summary>
    public static async Task CreatePayment(string phone)
    {
        var orderId = "order-" + Guid.NewGuid().ToString("N")[..8];
        // Store the key with the order before sending, so a crash and restart reuses it instead of charging twice.
        var keyFile = Path.Combine(Path.GetTempPath(), $"paysafe-{orderId}.key");
        var key = File.Exists(keyFile) ? File.ReadAllText(keyFile) : $"{orderId}-attempt-1";
        File.WriteAllText(keyFile, key);
        using var client = new PaySafeClient();
        try
        {
            var payment = await client.Payments.CreateAsync(
                new CreatePaymentParams(10000, new CustomerParams(phone) { Name = "Amina Juma" })
                {
                    Currency = "TZS",
                    Reference = orderId,
                    Description = "Order " + orderId,
                    Metadata = new JsonObject { ["order_id"] = orderId },
                },
                RequestOptions.WithIdempotencyKey(key));
            var replayed = payment.LastResponse?.IdempotentReplayed == true ? ", replayed" : "";
            Console.WriteLine($"Created {payment.Id} status={payment.Status} (HTTP {payment.LastResponse?.Status}{replayed})");
            var done = await client.Payments.WaitForTerminalAsync(payment.Id, new WaitOptions { OnUpdate = s => Console.WriteLine("  " + s) });
            Console.WriteLine(done.IsSuccessful ? $"Paid: amount {done.Amount} fee {done.Fee} net {done.Net}" : $"Not paid: {done.Status} {done.Failure?.Code}");
        }
        catch (PollingTimeoutException)
        {
            Console.WriteLine("Still pending after the timeout; rely on the webhook");
        }
        catch (ApiException e)
        {
            Console.Error.WriteLine("API error " + e);
        }
        finally
        {
            File.Delete(keyFile);
        }
    }

    /// <summary>Retrieves a payment by id and waits for a terminal state.</summary>
    public static async Task GetPayment(string id)
    {
        using var client = new PaySafeClient();
        try
        {
            var payment = await client.Payments.GetAsync(id);
            Console.WriteLine($"{payment.Id} {payment.Status} TZS {payment.Amount} for {payment.Customer?.Phone}");
            if (!payment.IsTerminal)
            {
                payment = await client.Payments.WaitForTerminalAsync(payment.Id);
                Console.WriteLine("Final status: " + payment.Status);
            }
        }
        catch (NotFoundException)
        {
            Console.Error.WriteLine("No such payment in this project and environment");
        }
    }

    /// <summary>Lists succeeded payments from the last 7 days, walking every page.</summary>
    public static async Task ListPayments()
    {
        using var client = new PaySafeClient();
        var page = await client.Payments.ListAsync(new ListPaymentsParams { Status = "succeeded", CreatedGte = DateTimeOffset.UtcNow.AddDays(-7).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), Limit = 50 });
        long total = 0;
        await foreach (var p in page.AutoPagingAsync())
        {
            Console.WriteLine($"{p.CreatedAt} {p.Id} TZS {p.Amount} {p.Reference}");
            total += p.Amount;
        }

        Console.WriteLine("Total: TZS " + total);
    }

    /// <summary>Refunds part of a succeeded payment and waits for the result.</summary>
    public static async Task Refund(string paymentId, long? amount)
    {
        using var client = new PaySafeClient();
        try
        {
            var refund = await client.Refunds.CreateAsync(new CreateRefundParams(paymentId) { Amount = amount, Reason = "requested_by_customer" }, RequestOptions.WithIdempotencyKey($"refund-{paymentId}-1"));
            Console.WriteLine($"Refund {refund.Id} {refund.Status}");
            var done = await client.Refunds.WaitForTerminalAsync(refund.Id);
            Console.WriteLine($"Final: {done.Status} {done.FailureReason}");
        }
        catch (InsufficientFundsException e)
        {
            Console.WriteLine($"Not enough available balance: have {e.Available}, need {e.Requested}");
        }
        catch (InvalidStateException e)
        {
            Console.WriteLine("Cannot refund: " + e.Message);
        }
    }

    /// <summary>Creates a hosted payment link, lists links, then pauses and archives the new one.</summary>
    public static async Task PaymentLink()
    {
        using var client = new PaySafeClient();
        var link = await client.PaymentLinks.CreateAsync(new CreatePaymentLinkParams("Workshop ticket")
        {
            Description = "One seat, Saturday session",
            Amount = 25000,
            CollectName = true,
            CollectEmail = true,
            MaxPayments = 50,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(14).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
        });
        Console.WriteLine($"Share this: {link.Url} ({link.Id})");
        foreach (var item in await client.PaymentLinks.ListAsync(new ListPaymentLinksParams { Status = "active", Limit = 10 }))
        {
            Console.WriteLine($"{item.Id} {item.Title} paid {item.PaidCount}/{item.MaxPayments?.ToString() ?? "∞"}");
        }

        var paused = await client.PaymentLinks.PauseAsync(link.Id);
        Console.WriteLine($"Paused: {paused.Status} state={paused.State}");
        Console.WriteLine("Archived: " + (await client.PaymentLinks.ArchiveAsync(link.Id)).Status);
    }

    /// <summary>Issues a control number for an invoice, reads it back with its payment entries, then cancels it.</summary>
    public static async Task ControlNumber()
    {
        using var client = new PaySafeClient();
        var number = await client.ControlNumbers.CreateAsync(new CreateControlNumberParams("Amina Juma", "Term 2 school fees", 450000)
        {
            PayerPhone = "+255712340000",
            PayerReference = "STU-2024-0091",
            Reference = "INV-2026-0042",
            PaymentType = "fees",
            Mode = "instalment",
            ExpiresAt = "2026-12-31",
            Instalments = new[] { new Instalment(225000, "2026-11-30T00:00:00Z"), new Instalment(225000, "2026-12-31T00:00:00Z") },
        });
        Console.WriteLine($"Control number {number.Formatted} ({number.Id}) pay at {number.PayUrl}");
        var detail = await client.ControlNumbers.GetAsync(number.Id);
        Console.WriteLine($"Balance TZS {detail.Balance}, {detail.Entries.Count} entries, {detail.PaymentStatus}");
        foreach (var e in detail.Entries)
        {
            Console.WriteLine($"  {e.PaidAt} {e.Status} {e.Amount} via {e.Method}");
        }

        foreach (var item in await client.ControlNumbers.ListAsync(new ListControlNumbersParams { State = "unpaid", Limit = 5 }))
        {
            Console.WriteLine($"{item.Formatted} {item.Payer.Name} owes {item.Balance}");
        }

        Console.WriteLine("Cancelled: " + (await client.ControlNumbers.CancelAsync(number.Id, "Issued in error during SDK example")).Status);
    }

    /// <summary>Sends TZS 5,000 to another PaySafe project by handle and lists recent transfers.</summary>
    public static async Task Transfer(string to)
    {
        using var client = new PaySafeClient();
        try
        {
            var t = await client.Transfers.CreateAsync(new CreateTransferParams(to, 5000) { Note = "Shared delivery cost" }, RequestOptions.WithIdempotencyKey($"transfer-{to}-{DateTime.UtcNow:yyyy-MM-dd}"));
            Console.WriteLine($"Transfer {t.Id} {t.Status} to {t.To.Name} ({t.To.Organization})");
            if (!t.IsTerminal)
            {
                t = await client.Transfers.WaitForTerminalAsync(t.Id);
                Console.WriteLine("Review finished: " + t.Status);
            }
        }
        catch (InsufficientFundsException e)
        {
            Console.WriteLine($"Not enough available balance (have {e.Available})");
        }

        foreach (var item in await client.Transfers.ListAsync(new ListParams { Limit = 5 }))
        {
            Console.WriteLine($"{item.CreatedAt} {item.Direction} {item.Amount} {item.Status}");
        }
    }

    /// <summary>Registers a webhook endpoint, stores its secret, disables it and deletes it again.</summary>
    public static async Task WebhookEndpoints(string url)
    {
        using var client = new PaySafeClient();
        var endpoint = await client.WebhookEndpoints.CreateAsync(new CreateWebhookEndpointParams(url) { Description = "Order fulfilment", Events = new[] { "payment.succeeded", "payment.failed", "refund.succeeded" } });
        // The secret is returned once. Put it in your secret store as PAYSAFE_WEBHOOK_SECRET.
        Console.WriteLine($"Endpoint {endpoint.Id} created; secret starts with {endpoint.Secret?[..20]}…");
        foreach (var item in await client.WebhookEndpoints.ListAsync())
        {
            Console.WriteLine($"{item.Id} {item.Status} {item.Url} streak={item.FailureStreak}");
        }

        Console.WriteLine("Now " + (await client.WebhookEndpoints.UpdateAsync(endpoint.Id, new UpdateWebhookEndpointParams { Status = "DISABLED" })).Status);
        await client.WebhookEndpoints.DeleteAsync(endpoint.Id);
        Console.WriteLine("Deleted");
    }

    /// <summary>Lists recent payment events and shows the delivery attempts for the newest one.</summary>
    public static async Task Events()
    {
        using var client = new PaySafeClient();
        var events = await client.Events.ListAsync(new ListEventsParams { Type = "payment.succeeded", From = DateTimeOffset.UtcNow.AddDays(-1).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), Limit = 10 });
        foreach (var e in events)
        {
            Console.WriteLine($"{e.CreatedAt} {e.Id} {e.Payment()?.Id}");
        }

        if (events.Count > 0)
        {
            var detail = await client.Events.GetAsync(events[0].Id);
            foreach (var d in detail.Deliveries)
            {
                Console.WriteLine($"  attempt {d.Attempt} {d.Status} HTTP {d.ResponseStatus?.ToString() ?? "-"} {d.LatencyMs?.ToString() ?? "-"}ms");
            }
        }
    }

    /// <summary>Reads the balance, the latest ledger entries and recent customers.</summary>
    public static async Task CustomersAndBalance()
    {
        using var client = new PaySafeClient();
        var balance = await client.Balance.GetAsync();
        Console.WriteLine($"Available TZS {balance.AvailableAmount()}, pending TZS {balance.PendingAmount()}");
        foreach (var tx in await client.Balance.TransactionsAsync(new ListParams { Limit = 5 }))
        {
            Console.WriteLine($"{tx.CreatedAt} {tx.Direction} {tx.Bucket} {tx.Amount} -> {tx.BalanceAfter}");
        }

        foreach (var c in await client.Customers.ListAsync(new ListCustomersParams { Limit = 5 }))
        {
            Console.WriteLine($"{c.Id} {c.Phone} paid {c.PaymentCount ?? 0} times, TZS {c.TotalPaid ?? 0}");
        }
    }

    /// <summary>Verifies the shared webhook test vector; see examples/webhooks/AspNetCoreWebhook.cs for a server.</summary>
    public static void VerifyWebhookSelfTest()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tests", "fixtures", "webhook-vector.json")))
        {
            dir = dir.Parent;
        }

        var v = JsonNode.Parse(File.ReadAllText(Path.Combine(dir!.FullName, "tests", "fixtures", "webhook-vector.json")))!.AsObject();
        var e = Webhooks.ConstructEvent(v["secret"]!.GetValue<string>(), Encoding.UTF8.GetBytes(v["body"]!.GetValue<string>()), v["header"]!.GetValue<string>(), now: v["nowValid"]!.GetValue<long>());
        Console.WriteLine($"Self-test ok: {e.Type} {e.Payment()?.Id}");
    }
}
