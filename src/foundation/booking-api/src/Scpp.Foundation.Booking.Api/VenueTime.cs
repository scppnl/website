namespace Scpp.Foundation.Booking.Api;

/// <summary>The time zone of the venue, where the dayparts are read: Amsterdam, whatever the server's zone.</summary>
internal static class VenueTime
{
    internal static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    /// <summary>The instant a time of day on a calendar day is reached at the venue.</summary>
    internal static DateTimeOffset At(DateOnly day, TimeOnly time) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(time, DateTimeKind.Unspecified), Zone), TimeSpan.Zero);

    /// <summary>The calendar day it is at the venue at this instant.</summary>
    internal static DateOnly DayOf(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);
}
