namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>What reservations keep members out of: the held dayparts, with an hour before and after, joined where they meet.</summary>
internal static class BlockedPeriods
{
    /// <summary>The time kept free before and after the rented hours, for the renter to arrive and leave.</summary>
    internal static readonly TimeSpan Margin = TimeSpan.FromHours(1);

    /// <summary>
    /// The blocked periods of these dayparts, the ones that start first first. Every daypart blocks from an hour before it starts
    /// to an hour after it ends, and windows that overlap or touch become one period, so neighbouring dayparts of one renter and
    /// back-to-back renters join up. The calculation is in instants, so a change between summer and winter time needs no care.
    /// </summary>
    internal static IReadOnlyList<BlockedPeriod> From(IEnumerable<BookedSlot> slots)
    {
        var merged = new List<BlockedPeriod>();
        foreach (var slot in slots.OrderBy(slot => slot.Start)) {
            var start = slot.Start - Margin;
            var end = slot.End + Margin;
            if (merged.Count > 0 && start <= merged[^1].End) {
                merged[^1] = merged[^1] with { End = end > merged[^1].End ? end : merged[^1].End };
            } else {
                merged.Add(new BlockedPeriod(start, end));
            }
        }

        return merged;
    }
}
