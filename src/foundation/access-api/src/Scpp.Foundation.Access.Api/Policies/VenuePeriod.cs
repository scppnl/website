namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>
/// A period as the clock and calendar in Amsterdam show it, also for its duration: a camp over a change of the clocks lasts what the
/// calendar shows. An end at 00:00 belongs to the day before, at 24:00. Nothing is rounded, so a second past a limit is past it.
/// </summary>
internal sealed record VenuePeriod
{
    private VenuePeriod(DateTime start, DateTime end)
    {
        Start = start;
        End = end;
    }

    /// <summary>Wall-clock time in Amsterdam.</summary>
    private DateTime Start { get; }

    private DateTime End { get; }

    private DateTime LastDate => End.TimeOfDay == TimeSpan.Zero && End.Date > Start.Date ? End.Date.AddDays(-1) : End.Date;

    internal TimeSpan StartTime => Start.TimeOfDay;

    internal TimeSpan EndTime => End - LastDate;

    internal TimeSpan Duration => End - Start;

    /// <summary>How many calendar days after the start date the period ends.</summary>
    internal int NightCount => (LastDate - Start.Date).Days;

    /// <summary>Every weekday the period covers, Monday = 0, each once.</summary>
    internal IEnumerable<int> Days
    {
        get {
            var first = ((int)Start.DayOfWeek + 6) % 7;
            return Enumerable.Range(0, Math.Min(NightCount, 6) + 1).Select(offset => (first + offset) % 7);
        }
    }

    internal static VenuePeriod Of(DateTimeOffset start, DateTimeOffset end) => new(WallClock(start), WallClock(end));

    private static DateTime WallClock(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, VenueTime.Zone).DateTime;
}
