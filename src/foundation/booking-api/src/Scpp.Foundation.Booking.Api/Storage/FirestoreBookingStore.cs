using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Stores bookings in the <c>booking-requests</c> collection of the project's Firestore database.</summary>
internal sealed class FirestoreBookingStore(FirestoreClient firestore) : IBookingStore
{
    public async Task<BookingCreation> CreateAsync(BookingRecord booking, CancellationToken cancellationToken)
    {
        var result = await firestore.CreateAsync(BookingCollections.Bookings, booking.Id, BookingDocumentWriter.ToContent(booking), cancellationToken);
        if (result.Outcome == FirestoreWriteOutcome.Written) {
            return new(new(booking, result.UpdateTime!), BookingCreationKind.Created);
        }

        // The id is taken: an earlier submission. Read what it left, which a retry is compared with.
        var existing = await firestore.GetAsync(BookingCollections.Bookings, booking.Id, cancellationToken)
            ?? throw new FirestoreException("provider-error");
        return new(BookingDocumentReader.Read(existing), BookingCreationKind.Existing);
    }

    public async Task<StoredBooking?> ClaimNotificationAsync(StoredBooking stored, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var update = new FirestoreUpdate(stored.UpdateTime, BookingDocumentWriter.ClaimFields, BookingDocumentWriter.ClaimContent(now));
        var result = await firestore.UpdateAsync(BookingCollections.Bookings, stored.Booking.Id, update, cancellationToken);
        return result.Outcome == FirestoreWriteOutcome.Written
            ? new StoredBooking(stored.Booking with { NotificationClaimedAt = now }, result.UpdateTime!)
            : null;
    }

    public async Task<bool> ReleaseNotificationAsync(StoredBooking claimed, CancellationToken cancellationToken)
    {
        var update = new FirestoreUpdate(claimed.UpdateTime, BookingDocumentWriter.ClaimFields, BookingDocumentWriter.ReleaseContent());
        var result = await firestore.UpdateAsync(BookingCollections.Bookings, claimed.Booking.Id, update, cancellationToken);
        return result.Outcome == FirestoreWriteOutcome.Written;
    }

    public async Task<bool> MarkTeamNotifiedAsync(StoredBooking claimed, CancellationToken cancellationToken)
    {
        var update = new FirestoreUpdate(claimed.UpdateTime, BookingDocumentWriter.NotifiedFields, BookingDocumentWriter.NotifiedContent());
        var result = await firestore.UpdateAsync(BookingCollections.Bookings, claimed.Booking.Id, update, cancellationToken);
        return result.Outcome == FirestoreWriteOutcome.Written;
    }
}
