namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

internal static class BoldWebKeyEndpoints
{
    /// <summary>Named so that tests can replace Bold.</summary>
    internal const string Client = "booking-web-key-bold";

    /// <summary>Fixed, so a configuration mistake can never send the API key somewhere else.</summary>
    internal static readonly Uri BaseAddress = new("https://api.boldsmartlock.com/");
}
