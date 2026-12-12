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

    public Task<bool> MarkTeamNotifiedAsync(StoredBooking stored, CancellationToken cancellationToken)
    {
        if (FailToMark) {
            throw new FirestoreException("timeout");
        }

        if (!Bookings.TryGetValue(stored.Booking.Id, out var current) || current.UpdateTime != stored.UpdateTime) {
            return Task.FromResult(false);
        }

        Bookings[stored.Booking.Id] = new StoredBooking(current.Booking with { TeamNotified = true }, $"v{++version}");
        return Task.FromResult(true);
    }
}
