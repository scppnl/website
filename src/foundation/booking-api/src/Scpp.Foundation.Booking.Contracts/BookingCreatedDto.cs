namespace Scpp.Foundation.Booking.Contracts;

/// <summary>Without anything the renter sent.</summary>
public sealed class BookingCreatedDto
{
    public required string Id { get; init; }

    public required BookingStatus Status { get; init; }
}
