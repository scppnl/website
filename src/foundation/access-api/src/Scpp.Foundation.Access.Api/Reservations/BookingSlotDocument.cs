namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>The part of a slot document of the booking API this API needs: when the held daypart is, which reservation holds it, and until when the document counts.</summary>
/// <param name="Start">When the daypart starts.</param>
/// <param name="End">When the daypart ends.</param>
/// <param name="ExpiresAt">The booking's <c>expiresAt</c>: Firestore deletes the document some time after it, and it counts as gone before that.</param>
/// <param name="BookingId">The id of the reservation that holds the daypart.</param>
internal sealed record BookingSlotDocument(DateTimeOffset Start, DateTimeOffset End, DateTimeOffset ExpiresAt, string BookingId);
