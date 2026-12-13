namespace Scpp.Foundation.Booking.Contracts;

/// <summary>A daypart that is held. It says nothing about who holds it or what is rented.</summary>
public sealed class TakenDaypartDto
{
    /// <summary>The day, <c>yyyy-MM-dd</c>.</summary>
    public required DateOnly Date { get; init; }

    /// <summary><c>ochtend</c>, <c>middag</c> or <c>avond</c>.</summary>
    public required string Daypart { get; init; }
}
