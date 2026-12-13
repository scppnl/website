namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>A time in which no access can be requested. It starts at <see cref="Start"/> and ends just before <see cref="End"/>.</summary>
internal sealed record BlockedPeriod(DateTimeOffset Start, DateTimeOffset End)
{
    /// <summary>True when the period from <paramref name="start"/> to <paramref name="end"/> shares time with this one. Ending exactly where this one starts, or starting where it ends, does not.</summary>
    internal bool Overlaps(DateTimeOffset start, DateTimeOffset end) => start < End && Start < end;
}
