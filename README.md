# PaySafe .NET SDK

Official .NET library for the [PaySafe](https://paysafe.co.tz) payments API. Accept mobile-money payments in Tanzania, issue refunds, control numbers and payment links, move money between projects, and receive signed webhooks.

Part of the [PaySafe SDK directory](https://github.com/AmDev255/paysafe-sdks). API reference: https://paysafe.co.tz/docs.

## Features

- Every served PaySafe API operation (29 operations, 10 resources) with typed request and response models
- Sandbox and production selected automatically from the key prefix
- Safe retries that honour `Retry-After`, idempotency keys that survive retries, cursor pagination helpers
- Polling helpers that wait for a payment, refund or transfer to reach a terminal state
- Webhook signature verification with secret rotation support and constant-time comparison
- One structured exception per documented error code, every error carries the request id
- Configurable timeouts, base URL, logger and HTTP client

## Installation

```bash
dotnet add package PaySafe.Tz
```

## Requirements

.NET 8 or newer. Uses `HttpClient` and `System.Text.Json`; all calls are async.

## Authentication

Create a secret key in the dashboard under API keys. Test keys start with `paysafe_test_`, live keys with `paysafe_live_`. Keep keys on the server; never ship them in browsers or mobile apps. The SDK reads `PAYSAFE_SECRET_KEY` when no key is passed.

## Sandbox setup

Use a `paysafe_test_` key. The sandbox is the same API with a simulated provider; the last four digits of the customer phone choose the outcome (`0000` succeeds, `1111` is declined, `4444` expires, see the [Sandbox guide](https://paysafe.co.tz/docs/sandbox)).

## Production setup

Switch to a `paysafe_live_` key once your organisation is verified. Register a live webhook endpoint and add your server's address to the project's IP allowlist. Nothing else changes.

## Quickstart

```csharp
using PaySafe;

using var client = new PaySafeClient(Environment.GetEnvironmentVariable("PAYSAFE_SECRET_KEY")!); // paysafe_test_… selects the sandbox

var payment = await client.Payments.CreateAsync(
    new CreatePaymentParams(10000, new CustomerParams("+255712340000") { Name = "Amina Juma" }) // TZS, integer
    {
        Reference = "order-8812",
    },
    RequestOptions.WithIdempotencyKey("order-8812-attempt-1")); // persist the key before calling
Console.WriteLine($"{payment.Id} {payment.Status}"); // 202 Accepted: still pending

var done = await client.Payments.WaitForTerminalAsync(payment.Id); // or wait for the webhook
if (done.IsSuccessful) Console.WriteLine($"Paid, net TZS {done.Net}");
```

## Supported API resources

| Resource | Operations |
|---|---|
| Payments | create, list, get, cancel, waitForTerminal |
| Payment links | create, list, get, update |
| Control numbers | create, list, get, cancel |
| Refunds | create, list, get, waitForTerminal |
| Top-ups | create, list, get |
| Balance | get, transactions |
| Customers | list, get |
| Transfers | create, list, get, waitForTerminal |
| Webhook endpoints | list, create, get, update, delete |
| Events | list, get |
| Webhooks | verifySignature, constructEvent |

Planned by PaySafe and not yet served (not included): `ping`, payouts (`createPayout`, `getPayout`), `rotateWebhookEndpointSecret`.

## Usage examples

Runnable programs live in the [`examples/PaySafe.Examples`](examples/PaySafe.Examples) console project (see [`examples/README.md`](examples/README.md)): authentication, creating and polling a payment, listing with pagination, refunds, payment links, control numbers, transfers, webhook endpoints, events, customers and balance, and a webhook self-test, plus an ASP.NET Core endpoint under `examples/webhooks/`.

Every resource exposes async methods (`CreateAsync`, `ListAsync`, `GetAsync`, …) that take an optional `RequestOptions` and a `CancellationToken`. Lists return a `Page<T>` with `Data`, `HasMore`, `NextCursor`, `NextPageAsync()` and `AutoPagingAsync()` (an `IAsyncEnumerable<T>`).

```csharp
// Pagination
await foreach (var p in (await client.Payments.ListAsync(new ListPaymentsParams { Status = "succeeded", Limit = 100 })).AutoPagingAsync()) { }

// Top-ups: add money to your own balance (Prompt = false opens the order for token, QR or hosted-page payment)
var topup = await client.Topups.CreateAsync(new CreateTopupParams(500000, "+255712345000") { Prompt = false, Reference = "FLOAT-DEC-03" });
var latest = await client.Topups.GetAsync(topup.Id); // latest.Checkout holds PayToken, Qr and Url once the order is open

// Refunds
var refund = await client.Refunds.CreateAsync(new CreateRefundParams(payment.Id) { Amount = 5000, Reason = "requested_by_customer" });

// Payment links and control numbers
var link = await client.PaymentLinks.CreateAsync(new CreatePaymentLinkParams("Workshop ticket") { Amount = 25000 });
var number = await client.ControlNumbers.CreateAsync(new CreateControlNumberParams("Amina Juma", "Term 2 fees", 450000));

// Transfers, balance, customers, events
var transfer = await client.Transfers.CreateAsync(new CreateTransferParams("merchant_shop", 5000));
var balance = await client.Balance.GetAsync();
var customer = await client.Customers.GetAsync("cus_…");
var evt = await client.Events.GetAsync("evt_…");

// Webhook endpoints (the secret is returned once)
var endpoint = await client.WebhookEndpoints.CreateAsync(new CreateWebhookEndpointParams("https://example.com/paysafe") { Events = new[] { "payment.succeeded" } });
```

Models are immutable records mirroring the API JSON (snake_case mapped to PascalCase); optional fields are nullable. Every returned object carries `LastResponse` with `Status`, `RequestId`, `RateLimit`, `IdempotentReplayed` and the `IdempotencyKey` that was sent. `RequestOptions` sets `IdempotencyKey`, `RequestId`, `Timeout`, `MaxRetries` and extra headers. The client is thread-safe and uses one `HttpClient`; pass your own through `PaySafeClientOptions.HttpClient` (build it with `AllowAutoRedirect = false`; the SDK rejects responses from any other origin).

Retries: 429 and 503 wait for `Retry-After`; `idempotency_in_progress` waits one second; 5xx and network errors are retried only when the request is idempotent (GET, PATCH, DELETE, or a POST with an idempotency key). The SDK generates a GUID key for `Payments.CreateAsync`, `Refunds.CreateAsync`, `Transfers.CreateAsync` and `Payments.CancelAsync` when you do not pass one; pass your own key derived from the order to survive process restarts.

Security: ids, filters, headers and amounts are validated before any request; path and query values are percent-encoded; the base URL must be https (plain http only for localhost or `AllowInsecureHttp`); redirects are never followed; response bodies are capped at 16 MB; the key never appears in exceptions or logs.

## Error handling

Every non-2xx response throws a subclass of `ApiException` chosen by the error code, with `Status`, `Code`, `Message`, `RequestId`, `Param`, `Details`, `DocUrl`, `RetryAfter` and `RateLimit`:

```csharp
try
{
    await client.Payments.CancelAsync(id);
}
catch (ValidationException e) { }        // 400: fix the request (e.Param names the field)
catch (InvalidStateException e) { }      // 409: read the object and decide again
catch (RateLimitException e) { }         // 429 after retries: back off e.RetryAfter seconds
catch (ApiException e) { }               // anything else from the API; e.ToString() is "code (status) message [request_id]"
catch (ApiConnectionException e) { }     // no response at all (DNS, TLS, timeout: ApiTimeoutException)
catch (InvalidRequestException e) { }    // rejected locally before any request was sent
```

Classes: ValidationException, AuthenticationException, PermissionException (`IsIpNotAllowed`, `ObservedIp`), FeatureDisabledException, NotFoundException, InsufficientFundsException (`Available`, `Requested`), ConflictException, IdempotencyConflictException, IdempotencyInProgressException, InvalidStateException, RateLimitException (`Scope`), ProviderException, ProviderUnavailableException, ServiceUnavailableException, InternalException, ApiConnectionException, ApiTimeoutException, ResponseTooLargeException, SignatureVerificationException, PollingTimeoutException, ConfigurationException, InvalidRequestException. Unknown codes map by HTTP status.

## Webhook integration

Verify the raw body before parsing it. `Webhooks.ConstructEvent` checks the `PaySafe-Signature` header (HMAC-SHA256 over `t.body`, 300 s tolerance, constant-time comparison, several `v1=` values during rotation) and returns a typed `Event`:

```csharp
using var buffer = new MemoryStream();
await request.Body.CopyToAsync(buffer); // exact bytes, never model-bound JSON
try
{
    var evt = Webhooks.ConstructEvent(secret, buffer.ToArray(), request.Headers["PaySafe-Signature"].FirstOrDefault());
    if (evt.Type == "payment.succeeded") MarkPaid(evt.Payment()?.Reference); // deduplicate on evt.Id first
}
catch (SignatureVerificationException)
{
    return Results.BadRequest();
}
```

`Webhooks.VerifySignature` returns a bool instead of throwing; the `IReadOnlyList<string>` overloads accept several secrets and a custom tolerance. `examples/webhooks/AspNetCoreWebhook.cs` shows a minimal API endpoint and `dotnet run --project examples/PaySafe.Examples -- verify-webhook` runs the self-test.

## Testing

```bash
dotnet format --verify-no-changes && dotnet build -warnaserror && dotnet test && dotnet pack src/PaySafe/PaySafe.csproj -c Release -o dist
```

Tests run offline against the fixtures in `tests/fixtures/` that are shared by every PaySafe SDK, with HTTP served by a scripted `HttpMessageHandler`. The integration tests run only when `PAYSAFE_SECRET_KEY` holds a `paysafe_test_` key (and optionally `PAYSAFE_BASE_URL`); they refuse live keys and use the sandbox phone suffixes documented at https://paysafe.co.tz/docs/sandbox. Examples live in a console project; see `examples/README.md`.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Report security issues as described in [SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE)
