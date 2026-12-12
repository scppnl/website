namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>One step in the life of a stored booking.</summary>
internal sealed record BookingHistoryRecord(BookingHistoryEvent Event, DateTimeOffset At);
