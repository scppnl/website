using Scpp.Foundation.Booking.Api.Dayparts;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>
/// What a reservation keeps members out of: its dayparts, with an hour before and after, joined where they meet. The access API
/// works the same calculation out from the slot documents; both are tested against the same cases.
/// </summary>
internal static class BlockedPeriods
{
    /// <summary>The time kept free before and after the rented hours, for the renter to arrive and leave.</summary>
    internal static readonly TimeSpan Margin = TimeSpan.FromHours(1);

    /// <summary>
    /// The blocked periods of the dayparts of one day, the ones that start first first. Every daypart blocks from an hour before it
    /// starts to an hour after it ends, and windows that overlap or touch become one period, so neighbouring dayparts join up. The
    /// calculation is in instants, so a change between summer and winter time needs no care. A name that is not a daypart is left out.
    /// </summary>
    internal static IReadOnlyList<BlockedPeriod> For(DateOnly day, IEnumerable<string> dayparts) =>
        From([.. dayparts
            .Select(DaypartCatalog.Find)
            .OfType<Daypart>()
            .Select(daypart => (Start: daypart.StartOn(day), End: daypart.EndOn(day)))]);

    /// <summary>The blocked periods of held times, which may be anywhere and in any order.</summary>
    internal static IReadOnlyList<BlockedPeriod> From(IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> held)
    {
        var merged = new List<BlockedPeriod>();
        foreach (var (heldStart, heldEnd) in held.OrderBy(time => time.Start)) {
            var start = heldStart - Margin;
            var end = heldEnd + Margin;
            if (merged.Count > 0 && start <= merged[^1].End) {
                merged[^1] = merged[^1] with { End = end > merged[^1].End ? end : merged[^1].End };
            } else {
                merged.Add(new BlockedPeriod(start, end));
            }
        }

        return merged;
    }
}
