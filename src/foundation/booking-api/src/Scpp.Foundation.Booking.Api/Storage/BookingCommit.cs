namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>A change of a booking and of the slots it holds, which is stored together or not at all.</summary>
/// <param name="Before">The booking as it was read; null when the booking is new.</param>
/// <param name="After">The booking as it becomes.</param>
/// <param name="Slots">What happens to the slots.</param>
internal sealed record BookingCommit(StoredBooking? Before, BookingRecord After, IReadOnlyList<SlotWrite> Slots);
