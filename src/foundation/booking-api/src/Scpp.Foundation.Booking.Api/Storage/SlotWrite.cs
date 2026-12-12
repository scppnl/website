namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>One change to a slot document that goes with a change of a booking.</summary>
/// <param name="Kind">What is done.</param>
/// <param name="Slot">The slot: the new one for a create or replace, the one that is let go for a delete.</param>
/// <param name="UpdateTime">The version of the slot that was read; null for a create.</param>
internal sealed record SlotWrite(SlotWriteKind Kind, BookingSlotRecord Slot, string? UpdateTime);
