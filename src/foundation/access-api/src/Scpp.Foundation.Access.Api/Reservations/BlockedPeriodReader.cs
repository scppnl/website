using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.Reservations;

internal sealed class BlockedPeriodReader(IBookedSlotReader slots)
{
    /// <summary>Read in a <paramref name="transaction"/>, the commit that ends it fails when a daypart has been held in this time since.</summary>
    internal async Task<IReadOnlyList<BlockedPeriod>> ReadAsync(DateTimeOffset start, DateTimeOffset end, FirestoreTransaction? transaction, CancellationToken cancellationToken)
    {
        return PeriodsFor(await ReadSlotsAsync(start, end, transaction, cancellationToken), start, end);
    }

    /// <summary>A daypart blocks an hour on each side, so one that ends up to an hour before the period still reaches into it.</summary>
    internal Task<IReadOnlyList<BookedSlot>> ReadSlotsAsync(DateTimeOffset start, DateTimeOffset end, FirestoreTransaction? transaction, CancellationToken cancellationToken) =>
        slots.ReadAsync(start - BlockedPeriods.Margin, end + BlockedPeriods.Margin, transaction, cancellationToken);

    /// <summary>Only the dayparts that reach into this period are merged, so the answer is the same whether the dayparts were read for this period alone or together with others: a rental next to the period, which another period read along, does not join the blocked period of this one.</summary>
    internal static IReadOnlyList<BlockedPeriod> PeriodsFor(IEnumerable<BookedSlot> held, DateTimeOffset start, DateTimeOffset end) =>
        [.. BlockedPeriods.From(held.Where(slot => slot.Start < end + BlockedPeriods.Margin && start - BlockedPeriods.Margin < slot.End)).Where(period => period.Overlaps(start, end))];
}
