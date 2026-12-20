using Scpp.Foundation.Booking.Api;

var app = BookingApi.Build(args);
await app.RunAsync();
return 0;
