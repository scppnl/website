using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>
/// Reads the access requests with two queries, one per status, each with the field mask of <see cref="AccessRequestFields"/>:
/// an equality filter on one field needs only the single-field index Firestore creates itself, and the mask keeps everything else out
/// of the answer. Requests whose period has ended are left out here, because nothing can conflict with them any more.
/// </summary>
internal sealed class FirestoreAccessPeriodReader(FirestoreClient firestore, TimeProvider clock) : IAccessPeriodReader
{
    public async Task<IReadOnlyList<AccessPeriod>> ReadAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var open = new List<AccessPeriod>();
        foreach (var status in new[] { AccessConflictStatus.Pending, AccessConflictStatus.Approved }) {
            var query = FirestoreQuery.StringEqualsSelecting(AccessRequestFields.Collection, AccessRequestFields.Status,
                AccessPeriodDocumentReader.Wire(status), AccessRequestFields.Mask);
            var documents = await firestore.QueryAsync(query, cancellationToken);
            open.AddRange(documents.Select(document => AccessPeriodDocumentReader.Read(document, status)).Where(period => period.End > now));
        }

        return open;
    }
}
