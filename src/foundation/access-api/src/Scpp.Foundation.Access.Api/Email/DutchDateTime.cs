using System.Globalization;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>
/// Times as the foundation's members read them: Dutch, in Amsterdam time, whatever the server's zone or culture. The names are
/// fixed here, so nothing depends on the culture data of the machine.
/// </summary>
internal static class DutchDateTime
{
    private static readonly TimeZoneInfo VenueTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    /// <summary>Indexed by <see cref="DayOfWeek"/>, which starts on Sunday.</summary>
    private static readonly string[] Days = ["zondag", "maandag", "dinsdag", "woensdag", "donderdag", "vrijdag", "zaterdag"];

    private static readonly string[] Months =
        ["januari", "februari", "maart", "april", "mei", "juni", "juli", "augustus", "september", "oktober", "november", "december"];

    /// <summary>
    /// "zaterdag 19 december 2026 van 08:00 tot 14:00", or "zaterdag 19 december 2026 08:00 tot zondag 20 december 2026 08:00"
    /// when the period spans midnight in Amsterdam.
    /// </summary>
    internal static string Period(DateTimeOffset start, DateTimeOffset end)
    {
        var from = TimeZoneInfo.ConvertTime(start, VenueTimeZone);
        var to = TimeZoneInfo.ConvertTime(end, VenueTimeZone);
        return from.Date == to.Date
            ? $"{Day(from)} van {Clock(from)} tot {Clock(to)}"
            : $"{Day(from)} {Clock(from)} tot {Day(to)} {Clock(to)}";
    }

    private static string Day(DateTimeOffset value) => $"{Days[(int)value.DayOfWeek]} {value.Day} {Months[value.Month - 1]} {value.Year}";

    private static string Clock(DateTimeOffset value) => value.ToString("HH:mm", CultureInfo.InvariantCulture);
}
