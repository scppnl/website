using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Foundation.Booking.Api.WebKeys;

namespace Scpp.Foundation.Booking.Api.Email;

internal sealed record RenterEmail(BookingRecord Booking, BookingHistoryEvent Event, string Comment)
{
    internal string? WebKeyUrl { get; init; }

    internal IReadOnlyList<WebKeyPeriod> WebKeyPeriods { get; init; } = [];

    internal bool IsUndo => Event == BookingHistoryEvent.Undone;
}
