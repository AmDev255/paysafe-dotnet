// ASP.NET Core minimal API endpoint for PaySafe webhooks. Reviewed, not compiled in this repository.
// Add it to a `dotnet new web` project that references PaySafe.Tz.
using System.Collections.Concurrent;
using PaySafe;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var secret = Environment.GetEnvironmentVariable("PAYSAFE_WEBHOOK_SECRET")!;
var seen = new ConcurrentDictionary<string, byte>();

app.MapPost("/paysafe/webhook", async (HttpRequest request) =>
{
    using var buffer = new MemoryStream();
    await request.Body.CopyToAsync(buffer); // exact bytes, never the model-bound JSON
    Event evt;
    try
    {
        evt = Webhooks.ConstructEvent(secret, buffer.ToArray(), request.Headers[Webhooks.SignatureHeader].FirstOrDefault());
    }
    catch (SignatureVerificationException e)
    {
        return Results.BadRequest("invalid signature: " + e.Reason);
    }

    if (!seen.TryAdd(evt.Id, 0))
    {
        return Results.Ok("duplicate");
    }

    switch (evt.Type)
    {
        case "payment.succeeded":
            var payment = evt.Payment();
            Console.WriteLine($"paid {payment?.Id} {payment?.Amount}"); // mark the order paid
            break;
        case "payment.failed":
        case "payment.expired":
            Console.WriteLine("not paid: " + evt.Type);
            break;
        default:
            Console.WriteLine("ignored " + evt.Type);
            break;
    }

    return Results.Ok("ok");
});

app.Run();
