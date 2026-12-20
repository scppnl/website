namespace Scpp.Foundation.Access.Api.Endpoints;

internal sealed record DayRange(DateOnly First, DateOnly Last)
{
    internal DateTimeOffset Start => StartOfDay(First);

    internal DateTimeOffset End => StartOfDay(Last.AddDays(1));

    /// <summary>Summer time starts and ends at night, so midnight always exists, once.</summary>
    private static DateTimeOffset StartOfDay(DateOnly day) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), VenueTime.Zone), TimeSpan.Zero);
}
