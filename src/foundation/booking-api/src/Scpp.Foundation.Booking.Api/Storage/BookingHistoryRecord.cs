using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>One step in the life of a stored booking. What a manager did also says who did it, and a status change what it changed.</summary>
internal sealed record BookingHistoryRecord(BookingHistoryEvent Event, DateTimeOffset At)
{
    /// <summary>The manager's e-mail address in lowercase; null when the renter did it.</summary>
    public string? By { get; init; }

    /// <summary>The status before a change or an undo.</summary>
    public BookingStatus? From { get; init; }

    /// <summary>The status after a change or an undo, or the one a booking was added with.</summary>
    public BookingStatus? To { get; init; }

    public string? Comment { get; init; }

    /// <summary>For a change or an undo: whether the mail to the renter was accepted.</summary>
    public bool? Notified { get; init; }

    /// <summary>Whether this entry is a status change or an undo, which the booking's latest status change is read from.</summary>
    internal bool IsStatusChange => Event is BookingHistoryEvent.StatusChanged or BookingHistoryEvent.Undone;
}
