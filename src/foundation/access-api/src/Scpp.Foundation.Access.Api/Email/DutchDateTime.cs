using System.Globalization;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>The names are fixed here, so nothing depends on the culture data of the machine.</summary>
internal static class DutchDateTime
{
    /// <summary>Indexed by <see cref="DayOfWeek"/>, which starts on Sunday.</summary>
    private static readonly string[] Days = ["zondag", "maandag", "dinsdag", "woensdag", "donderdag", "vrijdag", "zaterdag"];

    private static readonly string[] Months =
        ["januari", "februari", "maart", "april", "mei", "juni", "juli", "augustus", "september", "oktober", "november", "december"];

    internal static string Period(DateTimeOffset start, DateTimeOffset end)
    {
        var from = TimeZoneInfo.ConvertTime(start, VenueTime.Zone);
        var to = TimeZoneInfo.ConvertTime(end, VenueTime.Zone);
        return from.Date == to.Date
            ? $"{Day(from)} van {Clock(from)} tot {Clock(to)}"
            : $"{Day(from)} {Clock(from)} tot {Day(to)} {Clock(to)}";
    }

    private static string Day(DateTimeOffset value) => $"{Days[(int)value.DayOfWeek]} {value.Day} {Months[value.Month - 1]} {value.Year}";

    private static string Clock(DateTimeOffset value) => value.ToString("HH:mm", CultureInfo.InvariantCulture);
}
