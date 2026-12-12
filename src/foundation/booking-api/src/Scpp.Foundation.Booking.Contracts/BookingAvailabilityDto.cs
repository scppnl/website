namespace Scpp.Foundation.Booking.Contracts;

/// <summary>The dayparts that are held in a range of days, both ends included.</summary>
public sealed class BookingAvailabilityDto
{
    public required DateOnly From { get; init; }

    public required DateOnly To { get; init; }

    /// <summary>Sorted by date and then by daypart in day order.</summary>
    public required IReadOnlyList<TakenDaypartDto> Taken { get; init; }
}
