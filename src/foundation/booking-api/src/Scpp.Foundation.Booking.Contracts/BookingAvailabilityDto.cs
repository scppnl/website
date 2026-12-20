namespace Scpp.Foundation.Booking.Contracts;

public sealed class BookingAvailabilityDto
{
    public required DateOnly From { get; init; }

    public required DateOnly To { get; init; }

    public required IReadOnlyList<TakenDaypartDto> Taken { get; init; }
}
