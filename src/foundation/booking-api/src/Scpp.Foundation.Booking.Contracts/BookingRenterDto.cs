namespace Scpp.Foundation.Booking.Contracts;

public sealed class BookingRenterDto
{
    public required string Name { get; init; }

    public required string Organisation { get; init; }

    public required string Email { get; init; }

    public required string Phone { get; init; }
}
