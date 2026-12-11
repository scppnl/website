namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>A daypart that an approved or completed reservation holds, as the booking API records it: only when, never by whom or for what.</summary>
/// <param name="Start">When the daypart starts.</param>
/// <param name="End">When the daypart ends.</param>
internal sealed record BookedSlot(DateTimeOffset Start, DateTimeOffset End);
