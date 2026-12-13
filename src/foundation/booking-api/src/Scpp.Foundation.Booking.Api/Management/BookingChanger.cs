using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>
/// Stores a change of a booking together with the slots it takes and lets go, in one commit: the booking is only written if it is
/// still the version that was read, a new slot only if its daypart is free, and a released slot only if it still names the booking.
/// Two managers who approve different bookings for one daypart cannot both win.
/// </summary>
internal sealed class BookingChanger(IBookingStore store, SlotPlanner planner)
{
    /// <summary>Tries once more after a failed commit that turns out to have been a race with something other than the booking itself.</summary>
    private const int Attempts = 2;

    /// <summary>Stores <paramref name="after"/> over <paramref name="before"/>, or as a new booking when <paramref name="before"/> is null. Throws <see cref="FirestoreException"/>.</summary>
    internal async Task<BookingChangeResult> ChangeAsync(StoredBooking? before, BookingRecord after, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++) {
            var plan = await planner.PlanAsync(before?.Booking, after, cancellationToken);
            if (plan.Taken.Count > 0) {
                return BookingChangeResult.SlotTaken(plan.Taken);
            }

            if (await store.CommitAsync(new(before, after, plan.Writes), cancellationToken) is { } stored) {
                return BookingChangeResult.Changed(stored);
            }

            // Not applied: find out why. A booking that moved on or is gone is the manager's to hear; a slot that moved is planned again.
            if (await FindWhyAsync(before, after.Id, cancellationToken) is { } why) {
                return why;
            }
        }

        throw new FirestoreException("provider-error");
    }

    private async Task<BookingChangeResult?> FindWhyAsync(StoredBooking? before, string id, CancellationToken cancellationToken)
    {
        if (before is not null) {
            return await FindMovedAsync(before, cancellationToken);
        }

        // A new booking is only refused when its id is taken: by a retry of the same request, or by another booking.
        return await store.GetAsync(id, cancellationToken) is { } existing ? BookingChangeResult.AlreadyExists(existing) : null;
    }

    private async Task<BookingChangeResult?> FindMovedAsync(StoredBooking before, CancellationToken cancellationToken)
    {
        var current = await store.GetAsync(before.Booking.Id, cancellationToken);
        if (current is null) {
            return BookingChangeResult.NotFound();
        }

        return current.UpdateTime == before.UpdateTime ? null : BookingChangeResult.Stale();
    }
}
