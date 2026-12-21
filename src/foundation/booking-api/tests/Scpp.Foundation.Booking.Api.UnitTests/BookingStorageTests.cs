using System.Text.Json.Nodes;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BookingStorageTests
{
    private const string Id = "3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b";

    [TestMethod]
    public async Task ABookingIsStoredAsOneDocumentInBookingRequestsWithTheDocumentedFields()
    {
        using var harness = new StorageHarness();

        var creation = await harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None);

        Assert.IsTrue(creation.IsNew);
        CollectionAssert.AreEqual(new[] { Id }, harness.Firestore.Ids("booking-requests").ToArray());
        var expected = JsonNode.Parse("""
            {
              "id": {"stringValue": "3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b"},
              "status": {"stringValue": "requested"},
              "source": {"stringValue": "form"},
              "renter": {"mapValue": {"fields": {
                "name": {"stringValue": "Test Renter"}, "organisation": {"stringValue": "Test Organisation"},
                "email": {"stringValue": "renter@example.org"}, "phone": {"stringValue": "0123456789"}}}},
              "building": {"stringValue": "beide"},
              "groupType": {"stringValue": "family"},
              "date": {"stringValue": "2027-03-13"},
              "dayparts": {"arrayValue": {"values": [{"stringValue": "ochtend"}, {"stringValue": "middag"}]}},
              "guests": {"integerValue": "30"},
              "remarks": {"stringValue": "Booking test"},
              "submittedAt": {"timestampValue": "2026-12-12T12:00:00Z"},
              "history": {"arrayValue": {"values": [{"mapValue": {"fields": {
                "event": {"stringValue": "submitted"}, "at": {"timestampValue": "2026-12-12T12:00:00Z"}}}}]}},
              "teamNotified": {"booleanValue": false},
              "expiresAt": {"timestampValue": "2027-06-13T22:00:00Z"}
            }
            """)!;
        Assert.IsTrue(JsonNode.DeepEquals(expected, harness.Firestore.Fields("booking-requests", Id)), harness.Firestore.Fields("booking-requests", Id).ToJsonString());
    }

    [TestMethod]
    public async Task AWebKeyThatIsScheduledWithTheBookingIsCreatedWithItAndReadBack()
    {
        using var harness = new StorageHarness();
        var key = new Scpp.Foundation.Booking.Api.WebKeys.WebKeyRecord
        {
            DesiredReference = "scpp-booking:test:abc123",
            Periods = [new(DateTimeOffset.Parse("2027-03-13T06:00:00Z"), DateTimeOffset.Parse("2027-03-13T10:00:00Z"))],
            EmailStatus = "none",
        };
        var booking = StorageHarness.Booking() with { WebKey = key };

        await harness.Bookings.CreateAsync(booking, CancellationToken.None);

        Assert.IsTrue(harness.Firestore.Fields("booking-requests", Id).ContainsKey("webKey"));
        var read = await harness.Bookings.GetAsync(Id, CancellationToken.None);
        var stored = read!.Booking.WebKey!;
        Assert.AreEqual("scpp-booking:test:abc123", stored.DesiredReference);
        Assert.AreEqual("pending", stored.Status);
        Assert.AreEqual("none", stored.EmailStatus);
        Assert.AreEqual(key.Periods![0], stored.Periods![0]);
    }

    [TestMethod]
    public async Task ABookingThatIsReadBackIsTheBookingThatWasStored()
    {
        using var harness = new StorageHarness();
        var booking = StorageHarness.Booking();
        await harness.Bookings.CreateAsync(booking, CancellationToken.None);

        var existing = await harness.Bookings.CreateAsync(booking, CancellationToken.None);

        Assert.IsFalse(existing.IsNew);
        Assert.AreEqual(booking.Renter, existing.Stored.Booking.Renter);
        Assert.AreEqual(booking.Date, existing.Stored.Booking.Date);
        CollectionAssert.AreEqual(booking.Dayparts.ToArray(), existing.Stored.Booking.Dayparts.ToArray());
        Assert.AreEqual(booking.ExpiresAt, existing.Stored.Booking.ExpiresAt);
        Assert.AreEqual(BookingStatus.Requested, existing.Stored.Booking.Status);
        CollectionAssert.AreEqual(booking.History.ToArray(), existing.Stored.Booking.History.ToArray(), "Fields an entry does not have stay absent: no From, To or Notified.");
        Assert.IsTrue(booking.IsSameSubmissionAs(existing.Stored.Booking));
    }

    [TestMethod]
    public async Task ATakenIdIsNeverOverwrittenAndAnswersWithWhatIsThere()
    {
        using var harness = new StorageHarness();
        await harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None);
        var before = harness.Firestore.Fields("booking-requests", Id).ToJsonString();

        var other = await harness.Bookings.CreateAsync(StorageHarness.Booking() with { Guests = 12, Remarks = "Different" }, CancellationToken.None);

        Assert.IsFalse(other.IsNew);
        Assert.AreEqual(30, other.Stored.Booking.Guests);
        Assert.AreEqual(before, harness.Firestore.Fields("booking-requests", Id).ToJsonString());
        Assert.IsTrue(harness.Firestore.Requests.Any(request => request.Uri.Query.Contains("currentDocument.exists=false", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task MarkingTheTeamNotifiedWritesOnlyThatFieldAndOnlyForTheVersionThatWasRead()
    {
        using var harness = new StorageHarness();
        var created = await harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None);
        var before = harness.Firestore.Fields("booking-requests", Id);

        Assert.IsTrue(await harness.Bookings.MarkTeamNotifiedAsync(created.Stored, CancellationToken.None));

        var after = harness.Firestore.Fields("booking-requests", Id);
        Assert.IsTrue(after["teamNotified"]!["booleanValue"]!.GetValue<bool>());
        after["teamNotified"] = before["teamNotified"]!.DeepClone();
        Assert.IsTrue(JsonNode.DeepEquals(before, after), "Nothing but teamNotified changed.");
        Assert.IsFalse(await harness.Bookings.MarkTeamNotifiedAsync(created.Stored, CancellationToken.None), "The version that was read is stale now.");
    }

    [TestMethod]
    public async Task ClaimingWritesOnlyTheClaimAndOnlyForTheVersionThatWasRead()
    {
        using var harness = new StorageHarness();
        var created = await harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None);
        var before = harness.Firestore.Fields("booking-requests", Id);
        var now = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

        var claimed = await harness.Bookings.ClaimNotificationAsync(created.Stored, now, CancellationToken.None);
        var second = await harness.Bookings.ClaimNotificationAsync(created.Stored, now, CancellationToken.None);

        Assert.IsNotNull(claimed);
        Assert.AreEqual(now, claimed.Booking.NotificationClaimedAt);
        Assert.AreNotEqual(created.Stored.UpdateTime, claimed.UpdateTime);
        Assert.IsNull(second, "The version that was read is stale now: the other request got the claim.");
        var after = harness.Firestore.Fields("booking-requests", Id);
        Assert.AreEqual("2026-12-12T12:00:00Z", after["notificationClaimedAt"]!["timestampValue"]!.GetValue<string>());
        after.Remove("notificationClaimedAt");
        Assert.IsTrue(JsonNode.DeepEquals(before, after), "Nothing but the claim was written.");
    }

    [TestMethod]
    public async Task AClaimIsReadBackAndReleasedByNamingItWithoutAValue()
    {
        using var harness = new StorageHarness();
        var created = await harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None);
        var before = harness.Firestore.Fields("booking-requests", Id);
        var claimed = await harness.Bookings.ClaimNotificationAsync(created.Stored, DateTimeOffset.UnixEpoch.AddDays(20000), CancellationToken.None);

        var read = await harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None);
        Assert.AreEqual(DateTimeOffset.UnixEpoch.AddDays(20000), read.Stored.Booking.NotificationClaimedAt);

        Assert.IsTrue(await harness.Bookings.ReleaseNotificationAsync(claimed!, CancellationToken.None));

        Assert.IsTrue(JsonNode.DeepEquals(before, harness.Firestore.Fields("booking-requests", Id)), "Released: the document is as it was.");
        Assert.IsFalse(await harness.Bookings.ReleaseNotificationAsync(claimed!, CancellationToken.None), "The claim that was held is stale now.");
    }

    [TestMethod]
    public async Task MarkingAClaimedBookingRemovesTheClaimAndAStaleClaimWritesNothing()
    {
        using var harness = new StorageHarness();
        var created = await harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None);
        var claimed = (await harness.Bookings.ClaimNotificationAsync(created.Stored, DateTimeOffset.UnixEpoch.AddDays(20000), CancellationToken.None))!;

        Assert.IsFalse(await harness.Bookings.MarkTeamNotifiedAsync(created.Stored, CancellationToken.None), "The unclaimed version is stale.");
        Assert.IsTrue(await harness.Bookings.MarkTeamNotifiedAsync(claimed, CancellationToken.None));

        var after = harness.Firestore.Fields("booking-requests", Id);
        Assert.IsTrue(after["teamNotified"]!["booleanValue"]!.GetValue<bool>());
        Assert.IsFalse(after.ContainsKey("notificationClaimedAt"));
    }

    [TestMethod]
    public async Task MarkingADeletedBookingWritesNothing()
    {
        using var harness = new StorageHarness();
        var created = await harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None);
        harness.Firestore.Remove("booking-requests", Id);

        Assert.IsFalse(await harness.Bookings.MarkTeamNotifiedAsync(created.Stored, CancellationToken.None));
        Assert.IsEmpty(harness.Firestore.Ids("booking-requests"));
    }

    [TestMethod]
    public async Task AStorageFailureIsReportedByCategoryOnly()
    {
        using var harness = new StorageHarness();
        harness.Firestore.Fail = System.Net.HttpStatusCode.InternalServerError;

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None));

        Assert.AreEqual("provider-error", exception.Category);
        Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("status", """{"stringValue":"bogus"}""")]
    [DataRow("status", """{"integerValue":"1"}""")]
    [DataRow("date", """{"stringValue":"13-03-2027"}""")]
    [DataRow("guests", """{"stringValue":"many"}""")]
    [DataRow("dayparts", """{"stringValue":"ochtend"}""")]
    [DataRow("teamNotified", """{"stringValue":"yes"}""")]
    [DataRow("expiresAt", """{"timestampValue":"soon"}""")]
    [DataRow("renter", """{"stringValue":"Test Renter"}""")]
    public async Task ADocumentWithoutTheShapeThisApiWritesIsUnusableAndNotGuessedAt(string field, string value)
    {
        using var harness = new StorageHarness();
        await harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None);
        var fields = harness.Firestore.Fields("booking-requests", Id);
        fields[field] = JsonNode.Parse(value);
        harness.Firestore.Seed("booking-requests", Id, fields);

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None));

        Assert.AreEqual("invalid-response", exception.Category);
    }

    [TestMethod]
    public async Task ADocumentWithAMissingFieldIsUnusable()
    {
        using var harness = new StorageHarness();
        await harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None);
        var fields = harness.Firestore.Fields("booking-requests", Id);
        fields.Remove("renter");
        harness.Firestore.Seed("booking-requests", Id, fields);

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Bookings.CreateAsync(StorageHarness.Booking(), CancellationToken.None));

        Assert.AreEqual("invalid-response", exception.Category);
    }

    [TestMethod]
    public void TwoSubmissionsAreTheSameWhenTheirBookingAndRenterFieldsAreAndNothingElse()
    {
        var booking = StorageHarness.Booking();

        Assert.IsTrue(booking.IsSameSubmissionAs(booking with { SubmittedAt = DateTimeOffset.UnixEpoch, TeamNotified = true }));
        Assert.IsFalse(booking.IsSameSubmissionAs(booking with { Dayparts = ["ochtend"] }));
        Assert.IsFalse(booking.IsSameSubmissionAs(booking with { Dayparts = ["middag", "ochtend"] }));
        Assert.IsFalse(booking.IsSameSubmissionAs(booking with { Building = "klein" }));
        Assert.IsFalse(booking.IsSameSubmissionAs(booking with { Renter = booking.Renter with { Phone = "" } }));
    }
}
