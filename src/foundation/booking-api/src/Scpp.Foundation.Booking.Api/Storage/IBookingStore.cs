namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Where bookings are kept. Every call can throw <see cref="Scpp.Shared.Firestore.FirestoreException"/>.</summary>
internal interface IBookingStore
{
    /// <summary>
    /// Stores the booking under its id, never over another: when the id is taken, the booking that is there is returned and
    /// nothing is written.
    /// </summary>
    Task<BookingCreation> CreateAsync(BookingRecord booking, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the booking as announced to the rental team, if it is still the version that was read. Returns false when it was
    /// changed or deleted meanwhile; nothing is written then.
    /// </summary>
    Task<bool> MarkTeamNotifiedAsync(StoredBooking stored, CancellationToken cancellationToken);
}
