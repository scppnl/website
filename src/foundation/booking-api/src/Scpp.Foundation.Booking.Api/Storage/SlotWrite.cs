namespace Scpp.Foundation.Booking.Api.Storage;

internal sealed record SlotWrite(SlotWriteKind Kind, BookingSlotRecord Slot, string? UpdateTime);
