# Examples

`PaySafe.Examples` is a console project that references the SDK source. Each example reads `PAYSAFE_SECRET_KEY`:

```bash
PAYSAFE_SECRET_KEY=paysafe_test_... dotnet run --project examples/PaySafe.Examples -- auth
dotnet run --project examples/PaySafe.Examples -- create-payment +255712340000
dotnet run --project examples/PaySafe.Examples -- verify-webhook      # self-test against the shared vector
```

Names: `auth`, `create-payment`, `get-payment`, `list-payments`, `refund`, `payment-link`, `control-number`, `transfer`, `webhook-endpoints`, `events`, `customers-and-balance`, `verify-webhook`.

`webhooks/AspNetCoreWebhook.cs` shows the same verification inside an ASP.NET Core minimal API.
