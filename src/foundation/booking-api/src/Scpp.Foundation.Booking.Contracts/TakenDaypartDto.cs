namespace Scpp.Foundation.Booking.Contracts;

/// <summary>It says nothing about who holds it or what is rented.</summary>
public sealed class TakenDaypartDto
{
    public required DateOnly Date { get; init; }

    public required string Daypart { get; init; }
}
