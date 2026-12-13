namespace Scpp.Foundation.Booking.Api.Dayparts;

/// <summary>One part of a day that can be rented, read at the venue.</summary>
/// <param name="Name">The wire name: <c>ochtend</c>, <c>middag</c> or <c>avond</c>.</param>
/// <param name="Start">When it starts, at the venue.</param>
/// <param name="End">When it ends, at the venue.</param>
internal sealed record Daypart(string Name, TimeOnly Start, TimeOnly End)
{
    /// <summary>The instant the daypart starts on a day.</summary>
    internal DateTimeOffset StartOn(DateOnly day) => VenueTime.At(day, Start);

    /// <summary>The instant the daypart ends on a day.</summary>
    internal DateTimeOffset EndOn(DateOnly day) => VenueTime.At(day, End);
}
