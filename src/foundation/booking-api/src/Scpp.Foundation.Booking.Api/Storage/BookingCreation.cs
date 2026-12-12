namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>What storing a booking under its submission id came to.</summary>
/// <param name="Stored">The booking as stored: the new one, or the one an earlier submission with the same id left.</param>
/// <param name="Kind">Whether <paramref name="Stored"/> was written by this call.</param>
internal sealed record BookingCreation(StoredBooking Stored, BookingCreationKind Kind)
{
    internal bool IsNew => Kind == BookingCreationKind.Created;
}
