namespace Scpp.Foundation.Access.Api.Reservations;

internal static class BlockedPeriods
{
    /// <summary>For the renter to arrive and leave.</summary>
    internal static readonly TimeSpan Margin = TimeSpan.FromHours(1);

    /// <summary>The calculation is in instants, so a change between summer and winter time needs no care.</summary>
    internal static IReadOnlyList<BlockedPeriod> From(IEnumerable<BookedSlot> slots)
    {
        var merged = new List<BlockedPeriod>();
        foreach (var slot in slots.OrderBy(slot => slot.Start)) {
            var start = slot.Start - Margin;
            var end = slot.End + Margin;
            if (merged.Count > 0 && start <= merged[^1].End) {
                var last = merged[^1];
                merged[^1] = last with { End = end > last.End ? end : last.End, BookingIds = With(last.BookingIds, slot.BookingId) };
            } else {
                merged.Add(new BlockedPeriod(start, end, [slot.BookingId]));
            }
        }

        return merged;
    }

    private static string[] With(IReadOnlyList<string> ids, string id) => ids.Contains(id, StringComparer.Ordinal) ? [.. ids] : [.. ids, id];
}
