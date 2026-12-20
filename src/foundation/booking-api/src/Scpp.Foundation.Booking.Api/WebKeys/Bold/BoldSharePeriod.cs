using System.Globalization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>A request's period as Bold takes it: local dates and times, which for these doors are Amsterdam time.</summary>
internal sealed record BoldSharePeriod(string StartDate, string StartTime, string EndDate, string EndTime)
{
    internal static BoldSharePeriod Of(DateTimeOffset start, DateTimeOffset end)
    {
        var from = TimeZoneInfo.ConvertTime(start, VenueTime.Zone);
        var to = TimeZoneInfo.ConvertTime(end, VenueTime.Zone);
        return new(Date(from), Time(from), Date(to), Time(to));
    }

    /// <summary>
    /// Whether Bold can be told this period unambiguously. Bold takes a local date and time without an offset, so an instant in the
    /// hour that occurs twice when summer time ends (02:00 to 03:00 local, 31 October 2027) cannot be sent: it would name two moments.
    /// </summary>
    internal static bool IsRepresentable(DateTimeOffset start, DateTimeOffset end) =>
        !VenueTime.Zone.IsAmbiguousTime(start) && !VenueTime.Zone.IsAmbiguousTime(end);

    private static string Date(DateTimeOffset value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Time(DateTimeOffset value) => value.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}
