namespace Scpp.Foundation.Booking.Api.Storage;

internal sealed record BookingCreation(StoredBooking Stored, BookingCreationKind Kind)
{
    internal bool IsNew => Kind == BookingCreationKind.Created;
}
