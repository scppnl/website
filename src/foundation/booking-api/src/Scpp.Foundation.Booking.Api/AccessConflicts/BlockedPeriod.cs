namespace Scpp.Foundation.Booking.Api.AccessConflicts;

internal sealed record BlockedPeriod(DateTimeOffset Start, DateTimeOffset End)
{
    internal bool Overlaps(DateTimeOffset start, DateTimeOffset end) => start < End && Start < end;
}
