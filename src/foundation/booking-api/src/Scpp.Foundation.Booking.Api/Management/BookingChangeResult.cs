using Scpp.Foundation.Booking.Api.Storage;

namespace Scpp.Foundation.Booking.Api.Management;

internal sealed record BookingChangeResult
{
    private BookingChangeResult(BookingChangeOutcome outcome) => Outcome = outcome;

    internal BookingChangeOutcome Outcome { get; }

    internal StoredBooking? Stored { get; private init; }

    internal IReadOnlyList<string> Dayparts { get; private init; } = [];

    internal static BookingChangeResult Changed(StoredBooking stored) => new(BookingChangeOutcome.Changed) { Stored = stored };

    internal static BookingChangeResult AlreadyExists(StoredBooking stored) => new(BookingChangeOutcome.AlreadyExists) { Stored = stored };

    internal static BookingChangeResult NotFound() => new(BookingChangeOutcome.NotFound);

    internal static BookingChangeResult Stale() => new(BookingChangeOutcome.Stale);

    internal static BookingChangeResult SlotTaken(IReadOnlyList<string> dayparts) => new(BookingChangeOutcome.SlotTaken) { Dayparts = dayparts };
}
