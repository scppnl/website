using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Storage;

internal sealed record BookingHistoryRecord(BookingHistoryEvent Event, DateTimeOffset At)
{
    public string? By { get; init; }

    public BookingStatus? From { get; init; }

    public BookingStatus? To { get; init; }

    public string? Comment { get; init; }

    public bool? Notified { get; init; }

    internal bool IsStatusChange => Event is BookingHistoryEvent.StatusChanged or BookingHistoryEvent.Undone;
}
