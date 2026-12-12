namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Who rents, as the renter filled it in. Optional answers are stored as empty text.</summary>
internal sealed record BookingRenter(string Name, string Organisation, string Email, string Phone);
