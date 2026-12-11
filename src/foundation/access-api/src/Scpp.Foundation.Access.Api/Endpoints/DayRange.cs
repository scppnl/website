namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>Days in Amsterdam, from <paramref name="First"/> to <paramref name="Last"/>, both included.</summary>
internal sealed record DayRange(DateOnly First, DateOnly Last)
{
    /// <summary>The first instant of the range: midnight at the start of the first day, in Amsterdam.</summary>
    internal DateTimeOffset Start => StartOfDay(First);

    /// <summary>The instant the range ends: midnight at the start of the day after the last one, in Amsterdam.</summary>
    internal DateTimeOffset End => StartOfDay(Last.AddDays(1));

    /// <summary>Summer time starts and ends at night, so midnight always exists, once.</summary>
    private static DateTimeOffset StartOfDay(DateOnly day) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), VenueTime.Zone), TimeSpan.Zero);
}
