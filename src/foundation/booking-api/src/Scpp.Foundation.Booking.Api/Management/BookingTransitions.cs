using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Management;

internal static class BookingTransitions
{
    internal static bool Holds(BookingStatus status) => status is BookingStatus.Approved or BookingStatus.Completed;

    internal static bool IsFinalDecision(BookingStatus status) => status is BookingStatus.Rejected or BookingStatus.Cancelled;

    internal static bool IsForward(BookingStatus from, BookingStatus to) => (from, to) switch
    {
        (BookingStatus.Requested, BookingStatus.Approved or BookingStatus.Rejected or BookingStatus.Cancelled) => true,
        (BookingStatus.Approved, BookingStatus.Completed or BookingStatus.Cancelled) => true,
        (BookingStatus.Completed, BookingStatus.Cancelled) => true,
        _ => false,
    };

    internal static bool IsUndo(BookingRecord booking, BookingStatus to) =>
        booking.History.LastOrDefault() is { Event: BookingHistoryEvent.StatusChanged, From: { } from, To: { } now } && now == booking.Status && from == to;

    internal static BookingHistoryRecord? LatestChange(BookingRecord booking) => booking.History.LastOrDefault(entry => entry.IsStatusChange);
}
