using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>
/// Makes what a manager sees of stored access requests, with the warning about the reservations that overlap them: a pending or approved
/// request that has not ended, for a time in which the clubhouse is rented. The slot documents are read once for all the requests of an
/// answer, over the days they cover. Nothing is changed by what is found. When the slots cannot be read the requests are still
/// answered, marked as unchecked, so a failed check never looks like "no conflicts".
/// </summary>
internal sealed class AccessRequestDtoFactory(BlockedPeriodReader reader, TimeProvider clock, ILogger<AccessRequestDtoFactory> logger)
{
    /// <summary>One request, with its warning.</summary>
    internal async Task<AccessRequestDto> CreateAsync(StoredAccessRequest stored, CancellationToken cancellationToken) =>
        (await CreateAllAsync([stored], cancellationToken))[0];

    /// <summary>The requests, in the order given, with their warnings.</summary>
    internal async Task<AccessRequestDto[]> CreateAllAsync(IReadOnlyList<StoredAccessRequest> requests, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var open = requests.Where(stored => stored.Request.Status is AccessRequestStatus.Pending or AccessRequestStatus.Approved && stored.Request.End > now).ToList();
        if (open.Count == 0) {
            return [.. requests.Select(stored => stored.ToDto())];
        }

        IReadOnlyList<BookedSlot> held;
        try {
            // One read over the days that all the requests cover; each request then works out its own blocked periods from the dayparts
            // that reach into it, so its answer is the same in a list as on its own.
            held = await reader.ReadSlotsAsync(open.Min(stored => stored.Request.Start), open.Max(stored => stored.Request.End), null, cancellationToken);
        } catch (GoogleUnavailableException exception) {
            logger.LogWarning(exception, "Reservations could not be read to look for conflicts: {FailureCategory}", exception.Category);
            return [.. requests.Select(stored => stored.WithReservations(open.Contains(stored) ? ReservationWarning.NotChecked : ReservationWarning.None))];
        }

        return [.. requests.Select(stored => stored.WithReservations(ReservedFor(stored, open, held, now)))];
    }

    private static ReservationWarning ReservedFor(StoredAccessRequest stored, List<StoredAccessRequest> open, IReadOnlyList<BookedSlot> held, DateTimeOffset now)
    {
        if (!open.Contains(stored)) {
            return ReservationWarning.None;
        }

        // A period that has ended, margin included, is no conflict any more, as on the booking side: the slot stays in Firestore for months.
        var overlapping = BlockedPeriodReader.PeriodsFor(held, stored.Request.Start, stored.Request.End)
            .Where(period => period.End > now)
            .Select(period => new ReservedPeriodDto { Start = period.Start, End = period.End, BookingIds = period.BookingIds })
            .ToList();
        return overlapping.Count > 0 ? new ReservationWarning { Periods = overlapping } : ReservationWarning.None;
    }
}
