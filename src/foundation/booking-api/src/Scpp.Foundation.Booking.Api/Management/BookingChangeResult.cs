using Scpp.Foundation.Booking.Api.Storage;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>How a change of a booking came out.</summary>
internal sealed record BookingChangeResult
{
    private BookingChangeResult(BookingChangeOutcome outcome) => Outcome = outcome;

    internal BookingChangeOutcome Outcome { get; }

    /// <summary>The booking as stored, for <see cref="BookingChangeOutcome.Changed"/> and <see cref="BookingChangeOutcome.AlreadyExists"/> (the one that is there).</summary>
    internal StoredBooking? Stored { get; private init; }

    /// <summary>The dayparts another booking holds, for <see cref="BookingChangeOutcome.SlotTaken"/>.</summary>
    internal IReadOnlyList<string> Dayparts { get; private init; } = [];

    internal static BookingChangeResult Changed(StoredBooking stored) => new(BookingChangeOutcome.Changed) { Stored = stored };

    internal static BookingChangeResult AlreadyExists(StoredBooking stored) => new(BookingChangeOutcome.AlreadyExists) { Stored = stored };

    internal static BookingChangeResult NotFound() => new(BookingChangeOutcome.NotFound);

    internal static BookingChangeResult Stale() => new(BookingChangeOutcome.Stale);

    internal static BookingChangeResult SlotTaken(IReadOnlyList<string> dayparts) => new(BookingChangeOutcome.SlotTaken) { Dayparts = dayparts };
}
