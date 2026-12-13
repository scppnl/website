using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Email;

/// <summary>What the renter hears about: the reservation as it is now, and whether that is a change or an undo of one.</summary>
/// <param name="Booking">The reservation, in its new status.</param>
/// <param name="Event">What happened: <see cref="BookingHistoryEvent.StatusChanged"/> or <see cref="BookingHistoryEvent.Undone"/>.</param>
/// <param name="Comment">The manager's remark, or empty text.</param>
internal sealed record RenterEmail(BookingRecord Booking, BookingHistoryEvent Event, string Comment)
{
    /// <summary>Whether an earlier change is taken back; the mail then says the reservation was changed.</summary>
    internal bool IsUndo => Event == BookingHistoryEvent.Undone;
}
