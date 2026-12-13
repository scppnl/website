namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Where bookings are kept. Every call can throw <see cref="Scpp.Shared.Firestore.FirestoreException"/>.</summary>
internal interface IBookingStore
{
    /// <summary>
    /// Stores the booking under its id, never over another: when the id is taken, the booking that is there is returned and
    /// nothing is written.
    /// </summary>
    Task<BookingCreation> CreateAsync(BookingRecord booking, CancellationToken cancellationToken);

    /// <summary>The booking with its version; null when there is none, or when its <c>expiresAt</c> has passed and Firestore has not deleted it yet.</summary>
    Task<StoredBooking?> GetAsync(string id, CancellationToken cancellationToken);

    /// <summary>The bookings with this status, or all of them, in no particular order. Bookings that are past their <c>expiresAt</c> are left out.</summary>
    Task<IReadOnlyList<StoredBooking>> ListAsync(Contracts.BookingStatus? status, CancellationToken cancellationToken);

    /// <summary>
    /// Stores a change of a booking and its slots in one commit. Returns the booking as stored (with its new version), or null when
    /// a precondition was not met: the booking changed or is gone, or a slot is no longer as it was read. Nothing is written then.
    /// </summary>
    Task<StoredBooking?> CommitAsync(BookingCommit commit, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the history of a booking, if it is still the version that was read; used to record that the mail to the renter was
    /// accepted. Returns the booking as stored, or null when it changed or is gone meanwhile.
    /// </summary>
    Task<StoredBooking?> SetHistoryAsync(StoredBooking stored, IReadOnlyList<BookingHistoryRecord> history, CancellationToken cancellationToken);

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
