namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>A booking with the version it was read or written at, which a later change has to name.</summary>
/// <param name="Booking">The booking.</param>
/// <param name="UpdateTime">Firestore's <c>updateTime</c>: the booking's <c>revision</c>.</param>
internal sealed record StoredBooking(BookingRecord Booking, string UpdateTime);
