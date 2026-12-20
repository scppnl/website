namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>The booking's <c>expiresAt</c>: Firestore deletes the document some time after it, and it counts as gone before that.</summary>
internal sealed record BookingSlotDocument(DateTimeOffset Start, DateTimeOffset End, DateTimeOffset ExpiresAt, string BookingId);
