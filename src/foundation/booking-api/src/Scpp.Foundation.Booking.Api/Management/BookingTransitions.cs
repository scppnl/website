using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>Which status changes a manager can make, and which statuses hold dayparts.</summary>
internal static class BookingTransitions
{
    /// <summary>Whether a booking in this status holds its dayparts: only approved and completed ones do.</summary>
    internal static bool Holds(BookingStatus status) => status is BookingStatus.Approved or BookingStatus.Completed;

    /// <summary>Whether a booking in this status keeps only until three months after the decision: rejected and cancelled ones.</summary>
    internal static bool IsFinalDecision(BookingStatus status) => status is BookingStatus.Rejected or BookingStatus.Cancelled;

    /// <summary>The forward moves: a request is decided, an approved booking is completed, and any booking can be cancelled.</summary>
    internal static bool IsForward(BookingStatus from, BookingStatus to) => (from, to) switch
    {
        (BookingStatus.Requested, BookingStatus.Approved or BookingStatus.Rejected or BookingStatus.Cancelled) => true,
        (BookingStatus.Approved, BookingStatus.Completed or BookingStatus.Cancelled) => true,
        (BookingStatus.Completed, BookingStatus.Cancelled) => true,
        _ => false,
    };

    /// <summary>
    /// Whether moving to <paramref name="to"/> takes back the latest change: the latest history entry of the booking is a status change
    /// from <paramref name="to"/> into the status it has now. An edit, or an undo, ends the chance.
    /// </summary>
    internal static bool IsUndo(BookingRecord booking, BookingStatus to) =>
        booking.History.LastOrDefault() is { Event: BookingHistoryEvent.StatusChanged, From: { } from, To: { } now } && now == booking.Status && from == to;

    /// <summary>The latest status change or undo of the booking, if any.</summary>
    internal static BookingHistoryRecord? LatestChange(BookingRecord booking) => booking.History.LastOrDefault(entry => entry.IsStatusChange);
}
