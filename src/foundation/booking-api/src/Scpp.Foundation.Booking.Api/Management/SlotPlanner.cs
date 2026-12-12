using Scpp.Foundation.Booking.Api.Dayparts;
using Scpp.Foundation.Booking.Api.Storage;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>
/// Works out which slot documents a change of a booking creates, writes over and deletes, from the slots that are in Firestore now.
/// A booking holds its slots exactly while it is approved or completed.
/// </summary>
internal sealed class SlotPlanner(ISlotReader slots, TimeProvider clock)
{
    internal async Task<SlotPlan> PlanAsync(BookingRecord? before, BookingRecord after, CancellationToken cancellationToken)
    {
        var had = Held(before);
        var wanted = Held(after);
        if (had.Count == 0 && wanted.Count == 0) {
            return new([], []);
        }

        var existing = await ReadAsync(had.Concat(wanted).Select(slot => slot.Date).Distinct(), cancellationToken);
        var writes = new List<SlotWrite>();
        var taken = new List<string>();
        foreach (var slot in wanted.Where(slot => !had.Any(held => held.Id == slot.Id))) {
            Take(slot, after.Id, existing, writes, taken);
        }

        foreach (var slot in had.Where(slot => !wanted.Any(kept => kept.Id == slot.Id))) {
            // Only a slot that still names this booking is let go; another booking may hold it by now.
            if (existing.GetValueOrDefault(slot.Id) is { } found && found.Slot.BookingId == slot.BookingId) {
                writes.Add(new(SlotWriteKind.Delete, found.Slot, found.UpdateTime));
            }
        }

        return new(writes, [.. taken.OrderBy(DaypartCatalog.OrderOf)]);
    }

    private static IReadOnlyList<BookingSlotRecord> Held(BookingRecord? booking) =>
        booking is not null && BookingTransitions.Holds(booking.Status) ? BookingSlotRecord.For(booking) : [];

    private async Task<Dictionary<string, StoredSlot>> ReadAsync(IEnumerable<DateOnly> days, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, StoredSlot>();
        foreach (var day in days) {
            AddAll(found, await slots.OnDayAsync(day, cancellationToken));
        }

        return found;
    }

    private static void AddAll(Dictionary<string, StoredSlot> found, IEnumerable<StoredSlot> day)
    {
        foreach (var slot in day) {
            found[slot.Slot.Id] = slot;
        }
    }

    private void Take(BookingSlotRecord slot, string bookingId, Dictionary<string, StoredSlot> existing, List<SlotWrite> writes, List<string> taken)
    {
        if (!existing.TryGetValue(slot.Id, out var found)) {
            writes.Add(new(SlotWriteKind.Create, slot, null));
        } else if (found.Slot.BookingId == bookingId || found.Slot.ExpiresAt <= clock.GetUtcNow()) {
            // Left over from this booking, or from one that ran out: it holds nothing, so it can be written over.
            writes.Add(new(SlotWriteKind.Replace, slot, found.UpdateTime));
        } else {
            taken.Add(slot.Daypart);
        }
    }
}
