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
    /// Takes the claim on the mail to the rental team, if the booking is still the version that was read, so only one of two
    /// requests that read the same version gets to send it. Returns the booking as claimed (with its new version), or null when
    /// it was changed or deleted meanwhile, which means another request got there first; nothing is written then.
    /// </summary>
    Task<StoredBooking?> ClaimNotificationAsync(StoredBooking stored, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Gives the claim up after the mail failed, so a retry may send it at once. Returns false when the booking was changed or
    /// deleted meanwhile; the claim then runs out by itself.
    /// </summary>
    Task<bool> ReleaseNotificationAsync(StoredBooking claimed, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the booking as announced to the rental team and removes the claim, if it is still the version that was claimed.
    /// Returns false when it was changed or deleted meanwhile; nothing is written then.
    /// </summary>
    Task<bool> MarkTeamNotifiedAsync(StoredBooking claimed, CancellationToken cancellationToken);
}
