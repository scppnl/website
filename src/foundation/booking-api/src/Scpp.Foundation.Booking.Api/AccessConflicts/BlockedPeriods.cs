using Scpp.Foundation.Booking.Api.Dayparts;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>The access API works the same calculation out from the slot documents; both are tested against the same cases.</summary>
internal static class BlockedPeriods
{
    /// <summary>For the renter to arrive and leave.</summary>
    internal static readonly TimeSpan Margin = TimeSpan.FromHours(1);

    /// <summary>The calculation is in instants, so a change between summer and winter time needs no care.</summary>
    internal static IReadOnlyList<BlockedPeriod> For(DateOnly day, IEnumerable<string> dayparts) =>
        From([.. dayparts
            .Select(DaypartCatalog.Find)
            .OfType<Daypart>()
            .Select(daypart => (Start: daypart.StartOn(day), End: daypart.EndOn(day)))]);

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
