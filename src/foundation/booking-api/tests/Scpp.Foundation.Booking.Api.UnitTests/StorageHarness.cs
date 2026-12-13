using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>The real storage code on the real Firestore client, with Firestore replaced by <see cref="FakeFirestore"/>.</summary>
internal sealed class StorageHarness : IDisposable
{
    private readonly ServiceProvider provider;

    internal StorageHarness()
    {
        Firestore = new FakeFirestore();
        Clock = new EmailTestClock();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Booking:Firestore:ProjectId"] = "scpp-test-project" }).Build());
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment("Production"));
        services.AddFirestore("Booking:Firestore");
        services.AddHttpClient(FirestoreClients.Rest).ConfigurePrimaryHttpMessageHandler(() => Firestore);
        services.AddHttpClient(FirestoreClients.Metadata).ConfigurePrimaryHttpMessageHandler(() => new MetadataServerStub());
        provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<FirestoreClient>();
        Bookings = new FirestoreBookingStore(client, Clock);
        Slots = new FirestoreSlotReader(client, Clock);
    }

    internal FakeFirestore Firestore { get; }
    internal EmailTestClock Clock { get; }
    internal IBookingStore Bookings { get; }
    internal ISlotReader Slots { get; }

    public void Dispose() => provider.Dispose();

    internal static BookingRecord Booking(string id = "3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b") => new()
    {
        Id = id,
        Renter = new("Test Renter", "Test Organisation", "renter@example.org", "0123456789"),
        Building = "beide",
        GroupType = "family",
        Date = new DateOnly(2027, 3, 13),
        Dayparts = ["ochtend", "middag"],
        Guests = 30,
        Remarks = "Booking test",
        SubmittedAt = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero),
        History = [new BookingHistoryRecord(BookingHistoryEvent.Submitted, new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero))],
        ExpiresAt = BookingRetention.ExpiresAt(new DateOnly(2027, 3, 13)),
    };
}
