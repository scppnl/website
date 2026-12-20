namespace Scpp.Foundation.Booking.Api.Storage;

internal sealed record BookingCommit(StoredBooking? Before, BookingRecord After, IReadOnlyList<SlotWrite> Slots);
