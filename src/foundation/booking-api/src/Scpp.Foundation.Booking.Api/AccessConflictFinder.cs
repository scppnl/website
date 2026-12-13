using Scpp.Foundation.Booking.Api.Management;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>
/// Finds, for reservations that hold their dayparts, the pending and approved access requests that overlap what the reservation
/// keeps members out of. The access requests are read once per answer, and only when a reservation of the answer could still conflict.
/// Nothing is changed by what is found: it is a warning for a manager.
/// </summary>
internal sealed class AccessConflictFinder(IAccessPeriodReader reader, TimeProvider clock, ILogger<AccessConflictFinder> logger)
{
    /// <summary>
    /// The conflicts of these reservations. When the access requests cannot be read, the reservations that could have conflicts are
    /// reported as <see cref="AccessConflictCheck.IsUnavailable"/>, so a failed check never looks like "no conflicts".
    /// </summary>
    internal async Task<AccessConflictCheck> CheckAsync(IReadOnlyList<BookingRecord> bookings, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var candidates = bookings
            .Where(booking => BookingTransitions.Holds(booking.Status))
            .Select(booking => (booking.Id, Blocked: BlockedPeriods.For(booking.Date, booking.Dayparts).Where(period => period.End > now).ToList()))
            .Where(candidate => candidate.Blocked.Count > 0)
            .ToList();
        if (candidates.Count == 0) {
            return AccessConflictCheck.None;
        }

        IReadOnlyList<AccessPeriod> requests;
        try {
            requests = await reader.ReadAsync(cancellationToken);
        } catch (FirestoreException exception) {
            logger.LogWarning(exception, "Access requests could not be read to look for conflicts: {FailureCategory}", exception.Category);
            return new(new(), [.. candidates.Select(candidate => candidate.Id)]);
        }

        var found = new Dictionary<string, IReadOnlyList<AccessConflictDto>>();
        foreach (var (id, blocked) in candidates) {
            var overlapping = requests
                .Where(request => blocked.Any(period => period.Overlaps(request.Start, request.End)))
                .OrderBy(request => request.Start)
                .ThenBy(request => request.RequestId, StringComparer.Ordinal)
                .Select(request => new AccessConflictDto { RequestId = request.RequestId, Status = request.Status, Start = request.Start, End = request.End })
                .ToList();
            if (overlapping.Count > 0) {
                found[id] = overlapping;
            }
        }

        return new(found, []);
    }
}
