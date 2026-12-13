using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>An in-memory booking store with the same rules as Firestore: an id is never overwritten, and a change names the version it read.</summary>
internal sealed class FakeBookingStore : IBookingStore
{
    private int version;

    internal Dictionary<string, StoredBooking> Bookings { get; } = [];
    internal int CreateCalls { get; private set; }
    internal bool FailToCreate { get; set; }
    internal bool FailToMark { get; set; }
    internal bool FailToClaim { get; set; }
    internal bool FailToRelease { get; set; }
    internal int ClaimCalls { get; private set; }

    // The management routes are tested against the HTTP-level FakeFirestore, which also commits slots.
    public Task<StoredBooking?> GetAsync(string id, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<StoredBooking>> ListAsync(Scpp.Foundation.Booking.Contracts.BookingStatus? status, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<StoredBooking?> CommitAsync(BookingCommit commit, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<StoredBooking?> SetHistoryAsync(StoredBooking stored, IReadOnlyList<BookingHistoryRecord> history, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<BookingCreation> CreateAsync(BookingRecord booking, CancellationToken cancellationToken)
    {
        CreateCalls++;
        if (FailToCreate) {
            throw new FirestoreException("network");
        }

        if (Bookings.TryGetValue(booking.Id, out var existing)) {
            return Task.FromResult(new BookingCreation(existing, BookingCreationKind.Existing));
        }

        var stored = new StoredBooking(booking, $"v{++version}");
        Bookings[booking.Id] = stored;
        return Task.FromResult(new BookingCreation(stored, BookingCreationKind.Created));
    }

    public Task<StoredBooking?> ClaimNotificationAsync(StoredBooking stored, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ClaimCalls++;
        if (FailToClaim) {
            throw new FirestoreException("network");
        }

        if (!IsCurrent(stored)) {
            return Task.FromResult<StoredBooking?>(null);
        }

        var claimed = new StoredBooking(stored.Booking with { NotificationClaimedAt = now }, $"v{++version}");
        Bookings[stored.Booking.Id] = claimed;
        return Task.FromResult<StoredBooking?>(claimed);
    }

    public Task<bool> ReleaseNotificationAsync(StoredBooking claimed, CancellationToken cancellationToken)
    {
        if (FailToRelease) {
            throw new FirestoreException("timeout");
        }

        if (!IsCurrent(claimed)) {
            return Task.FromResult(false);
        }

        Bookings[claimed.Booking.Id] = new StoredBooking(claimed.Booking with { NotificationClaimedAt = null }, $"v{++version}");
        return Task.FromResult(true);
    }

    public Task<bool> MarkTeamNotifiedAsync(StoredBooking claimed, CancellationToken cancellationToken)
    {
        if (FailToMark) {
            throw new FirestoreException("timeout");
        }

        if (!IsCurrent(claimed)) {
            return Task.FromResult(false);
        }

        Bookings[claimed.Booking.Id] = new StoredBooking(claimed.Booking with { TeamNotified = true, NotificationClaimedAt = null }, $"v{++version}");
        return Task.FromResult(true);
    }

    private bool IsCurrent(StoredBooking stored) => Bookings.TryGetValue(stored.Booking.Id, out var current) && current.UpdateTime == stored.UpdateTime;
}
