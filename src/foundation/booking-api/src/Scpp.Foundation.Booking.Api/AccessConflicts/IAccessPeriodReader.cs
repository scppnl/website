using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>Where the periods of the access requests that are open or approved are read, without anything personal.</summary>
internal interface IAccessPeriodReader
{
    /// <summary>
    /// The pending and approved access requests whose period has not ended yet. Throws <see cref="FirestoreException"/> when they could
    /// not be read or what was read is unusable.
    /// </summary>
    Task<IReadOnlyList<AccessPeriod>> ReadAsync(CancellationToken cancellationToken);
}
