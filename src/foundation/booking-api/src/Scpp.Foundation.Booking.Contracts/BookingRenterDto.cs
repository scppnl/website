namespace Scpp.Foundation.Booking.Contracts;

/// <summary>Who rents, as the renter or a manager filled it in. Optional answers are empty text.</summary>
public sealed class BookingRenterDto
{
    public required string Name { get; init; }

    public required string Organisation { get; init; }

    public required string Email { get; init; }

    public required string Phone { get; init; }
}
