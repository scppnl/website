using Scpp.Foundation.Booking.Contracts;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Stores bookings in the <c>booking-requests</c> collection of the project's Firestore database.</summary>
internal sealed class FirestoreBookingStore(FirestoreClient firestore, TimeProvider clock) : IBookingStore
{
    public async Task<StoredBooking?> GetAsync(string id, CancellationToken cancellationToken)
    {
        var document = await firestore.GetAsync(BookingCollections.Bookings, id, cancellationToken);
        return document is null ? null : Live(BookingDocumentReader.Read(document));
    }

    public async Task<IReadOnlyList<StoredBooking>> ListAsync(BookingStatus? status, CancellationToken cancellationToken)
    {
        var query = status is { } wanted
            ? FirestoreQuery.StringEquals(BookingCollections.Bookings, "status", EnumWireName.Of(wanted, BookingJsonContext.Default.BookingStatus))
            : FirestoreQuery.All(BookingCollections.Bookings);
        var documents = await firestore.QueryAsync(query, cancellationToken);
        return [.. documents.Select(BookingDocumentReader.Read).Select(Live).OfType<StoredBooking>()];
    }

    public async Task<StoredBooking?> CommitAsync(BookingCommit commit, CancellationToken cancellationToken)
    {
        var writes = new List<FirestoreWrite> { BookingWrite(commit) };
        writes.AddRange(commit.Slots.Select(SlotWriteOf));
        var result = await firestore.CommitAsync(writes, cancellationToken);
        return result.Outcome == FirestoreCommitOutcome.Committed
            ? new StoredBooking(commit.After, result.UpdateTimes[0] ?? throw new FirestoreException("invalid-response"))
            : null;
    }

    public async Task<StoredBooking?> SetHistoryAsync(StoredBooking stored, IReadOnlyList<BookingHistoryRecord> history, CancellationToken cancellationToken)
    {
        var update = new FirestoreUpdate(stored.UpdateTime, BookingDocumentWriter.HistoryFields, BookingDocumentWriter.HistoryContent(history));
        var result = await firestore.UpdateAsync(BookingCollections.Bookings, stored.Booking.Id, update, cancellationToken);
        return result.Outcome == FirestoreWriteOutcome.Written
            ? new StoredBooking(stored.Booking with { History = history }, result.UpdateTime!)
            : null;
    }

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

    /// <summary>A booking that is past its <c>expiresAt</c> counts as gone, though Firestore's time-to-live policy may not have deleted it yet.</summary>
    private StoredBooking? Live(StoredBooking stored) => stored.Booking.ExpiresAt > clock.GetUtcNow() ? stored : null;

    private static FirestoreWrite BookingWrite(BookingCommit commit) => commit.Before is { } before
        ? FirestoreWrite.Update(BookingCollections.Bookings, commit.After.Id,
            new FirestoreUpdate(before.UpdateTime, BookingDocumentWriter.ManagementFields, BookingDocumentWriter.ManagementContent(commit.After)))
        : FirestoreWrite.Create(BookingCollections.Bookings, commit.After.Id, BookingDocumentWriter.ToContent(commit.After));

    private static FirestoreWrite SlotWriteOf(SlotWrite write) => write.Kind switch
    {
        SlotWriteKind.Create => FirestoreWrite.Create(BookingCollections.Slots, write.Slot.Id, SlotDocumentWriter.ToContent(write.Slot)),
        SlotWriteKind.Replace => FirestoreWrite.Update(BookingCollections.Slots, write.Slot.Id,
            new FirestoreUpdate(write.UpdateTime!, SlotDocumentWriter.Fields, SlotDocumentWriter.ToContent(write.Slot))),
        _ => FirestoreWrite.Delete(BookingCollections.Slots, write.Slot.Id, write.UpdateTime!),
    };
}
