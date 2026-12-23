using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>
/// Counts what the month limit of a policy counts: the requester's approved requests, automatic or by a manager, in the same
/// category, that start in the same calendar month in Amsterdam. An equality on one field needs no composite index.
/// </summary>
internal sealed class ApprovedRequestCounter(FirestoreClient firestore, TimeProvider clock)
{
    private const string RequesterEmail = "requester.email";

    /// <exception cref="FirestoreException">The requests could not be read.</exception>
    internal async Task<int> CountAsync(AccessRequestRecord request, FirestoreTransaction transaction, CancellationToken cancellationToken)
    {
        var query = FirestoreQuery.StringEquals(FirestoreAccessRequestStore.Collection, RequesterEmail, request.Requester.Email);
        var documents = await firestore.QueryAsync(query, transaction, cancellationToken);
        var approved = EnumWireName.Of(AccessRequestStatus.Approved, AccessJsonContext.Default.AccessRequestStatus);
        var month = MonthOf(request.Start);
        var now = clock.GetUtcNow();
        return documents.Count(document => document.Read(stored =>
            FirestoreFieldReader.Text(stored.Fields, "status") == approved &&
            stored.Fields.TryGetProperty("category", out _) && FirestoreFieldReader.Text(stored.Fields, "category") == request.Category &&
            FirestoreFieldReader.Instant(stored.Fields, "expiresAt") > now &&
            MonthOf(FirestoreFieldReader.Instant(stored.Fields, "start")) == month));
    }

    private static (int Year, int Month) MonthOf(DateTimeOffset instant)
    {
        var local = TimeZoneInfo.ConvertTime(instant, VenueTime.Zone);
        return (local.Year, local.Month);
    }
}
