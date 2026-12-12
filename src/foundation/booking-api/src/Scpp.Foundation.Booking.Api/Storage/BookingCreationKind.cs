namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Whether a booking was stored by this call, or the id was taken already.</summary>
internal enum BookingCreationKind
{
    /// <summary>This call stored the booking.</summary>
    Created,

    /// <summary>An earlier submission stored a booking under this id; nothing was written.</summary>
    Existing,
}
