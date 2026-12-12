namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>A slot with the version it was read at, which a change that takes or releases it has to name.</summary>
/// <param name="Slot">The slot.</param>
/// <param name="UpdateTime">Firestore's <c>updateTime</c> of the slot document.</param>
internal sealed record StoredSlot(BookingSlotRecord Slot, string UpdateTime);
