using System.Globalization;

namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>A request's period as Bold takes it: local dates and times, which for these doors are Amsterdam time.</summary>
internal sealed record BoldSharePeriod(string StartDate, string StartTime, string EndDate, string EndTime)
{
    internal static BoldSharePeriod Of(DateTimeOffset start, DateTimeOffset end)
    {
        var from = TimeZoneInfo.ConvertTime(start, VenueTime.Zone);
        var to = TimeZoneInfo.ConvertTime(end, VenueTime.Zone);
        return new(Date(from), Time(from), Date(to), Time(to));
    }

    private static string Date(DateTimeOffset value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Time(DateTimeOffset value) => value.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}
