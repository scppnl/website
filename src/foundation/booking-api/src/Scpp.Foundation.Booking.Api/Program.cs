using Scpp.Foundation.Booking.Api;
using Scpp.Foundation.Booking.Api.WebKeys;

if (args.Contains("--process-web-keys", StringComparer.Ordinal)) {
    await using var job = BookingApi.Build([.. args.Where(arg => arg != "--process-web-keys")]);
    await using var scope = job.Services.CreateAsyncScope();
    var success = await scope.ServiceProvider.GetRequiredService<WebKeyBatch>().RunAsync(CancellationToken.None);
    return success ? 0 : 1;
}

var app = BookingApi.Build(args);
await app.RunAsync();
return 0;
