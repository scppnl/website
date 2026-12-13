using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>
/// Reads the access requests with one query, the status in (pending, approved), with the field mask of <see cref="AccessRequestFields"/>:
/// an <c>IN</c> on one field needs only the single-field index Firestore creates itself, and the mask keeps everything else out of the
/// answer. It is one query on purpose: the answer is one snapshot, so a request whose decision changes between pending and approved while
/// the check runs is seen once, with one status, instead of being missed by two separate reads or seen twice. Requests whose period has
/// ended are left out here, because nothing can conflict with them any more.
/// </summary>
internal sealed class FirestoreAccessPeriodReader(FirestoreClient firestore, TimeProvider clock) : IAccessPeriodReader
{
    private static readonly string[] Statuses = [AccessPeriodDocumentReader.Wire(AccessConflictStatus.Pending), AccessPeriodDocumentReader.Wire(AccessConflictStatus.Approved)];

    public async Task<IReadOnlyList<AccessPeriod>> ReadAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var query = FirestoreQuery.StringInSelecting(AccessRequestFields.Collection, AccessRequestFields.Status, Statuses, AccessRequestFields.Mask);
        var documents = await firestore.QueryAsync(query, cancellationToken);
        return [.. documents.Select(AccessPeriodDocumentReader.Read).Where(period => period.End > now)];
    }
}
