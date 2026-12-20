namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>The opaque id of the reservation, never by whom or for what. Only managers are told, and only as a way to open the reservation.</summary>
internal sealed record BookedSlot(DateTimeOffset Start, DateTimeOffset End, string BookingId);
