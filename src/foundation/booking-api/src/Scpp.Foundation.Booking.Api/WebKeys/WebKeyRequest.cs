namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>The renter's name is for the provider's own view of the rental, so that a manager finds it there. Nothing else about the renter is passed.</summary>
internal sealed record WebKeyRequest(
    string Reference, IReadOnlyList<string> Doors, IReadOnlyList<WebKeyPeriod> Periods, string RenterName, string BookingId);
