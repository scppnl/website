using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>Works out the blocked periods that touch a period, from the held dayparts.</summary>
internal sealed class BlockedPeriodReader(IBookedSlotReader slots)
{
    /// <summary>
    /// The blocked periods that overlap the period from <paramref name="start"/> to <paramref name="end"/>, as a whole: one that
    /// starts before the period or ends after it is not cut. Throws <see cref="Google.GoogleUnavailableException"/> when the
    /// dayparts could not be read. Read in a <paramref name="transaction"/>, the commit that ends it fails when a daypart has been
    /// held in this time since.
    /// </summary>
    internal async Task<IReadOnlyList<BlockedPeriod>> ReadAsync(DateTimeOffset start, DateTimeOffset end, FirestoreTransaction? transaction, CancellationToken cancellationToken)
    {
        // A daypart blocks an hour on each side, so one that ends up to an hour before the period still reaches into it.
        var held = await slots.ReadAsync(start - BlockedPeriods.Margin, end + BlockedPeriods.Margin, transaction, cancellationToken);
        return [.. BlockedPeriods.From(held).Where(period => period.Overlaps(start, end))];
    }
}
