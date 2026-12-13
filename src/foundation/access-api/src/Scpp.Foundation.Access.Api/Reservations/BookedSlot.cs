namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>A daypart that an approved or completed reservation holds, as the booking API records it: when, and the opaque id of the reservation, never by whom or for what.</summary>
/// <param name="Start">When the daypart starts.</param>
/// <param name="End">When the daypart ends.</param>
/// <param name="BookingId">The id of the reservation that holds it, as the booking API writes it. Only managers are told, and only as a way to open the reservation.</param>
internal sealed record BookedSlot(DateTimeOffset Start, DateTimeOffset End, string BookingId);
