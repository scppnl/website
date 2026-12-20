namespace Scpp.Foundation.Booking.Api.Storage;

internal interface IBookingStore
{
    Task<BookingCreation> CreateAsync(BookingRecord booking, CancellationToken cancellationToken);

    Task<StoredBooking?> GetAsync(string id, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredBooking>> ListAsync(Contracts.BookingStatus? status, CancellationToken cancellationToken);

    Task<StoredBooking?> CommitAsync(BookingCommit commit, CancellationToken cancellationToken);

    Task<StoredBooking?> SetHistoryAsync(StoredBooking stored, IReadOnlyList<BookingHistoryRecord> history, CancellationToken cancellationToken);

    /// <summary>So only one of two requests that read the same version gets to send it.</summary>
    Task<StoredBooking?> ClaimNotificationAsync(StoredBooking stored, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>So a retry may send the mail at once.</summary>
    Task<bool> ReleaseNotificationAsync(StoredBooking claimed, CancellationToken cancellationToken);

    Task<bool> MarkTeamNotifiedAsync(StoredBooking claimed, CancellationToken cancellationToken);
}
