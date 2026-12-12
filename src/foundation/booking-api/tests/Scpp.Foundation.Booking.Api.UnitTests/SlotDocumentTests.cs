using System.Net;
using System.Text.Json.Nodes;
using Scpp.Foundation.Booking.Api.Dayparts;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>
/// The slot documents are a contract: pull request 2 writes them and the access API reads them from pull request 3 on. These
/// tests fail when the shape changes, so a change has to be made on purpose and in the README as well.
/// </summary>
[TestClass]
public sealed class SlotDocumentTests
{
    private static readonly DateOnly Day = new(2027, 3, 13);

    [TestMethod]
    public void ASlotDocumentHasTheDocumentedIdAndFields()
    {
        var slot = BookingSlotRecord.For(StorageHarness.Booking())[0];

        Assert.AreEqual("2027-03-13-ochtend", slot.Id);
        var json = JsonNode.Parse(SlotDocumentWriter.ToContent(slot).ReadAsStringAsync().GetAwaiter().GetResult())!;
        var expected = JsonNode.Parse("""
            {"fields": {
              "bookingId": {"stringValue": "3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b"},
              "date": {"stringValue": "2027-03-13"},
              "daypart": {"stringValue": "ochtend"},
              "start": {"timestampValue": "2027-03-13T07:00:00Z"},
              "end": {"timestampValue": "2027-03-13T11:00:00Z"},
              "expiresAt": {"timestampValue": "2027-06-13T22:00:00Z"}
            }}
            """)!;
        Assert.IsTrue(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [TestMethod]
    public void ABookingHoldsOneSlotPerDaypartInDayOrder()
    {
        var slots = BookingSlotRecord.For(StorageHarness.Booking() with { Dayparts = ["ochtend", "middag", "avond"] });

        CollectionAssert.AreEqual(new[] { "2027-03-13-ochtend", "2027-03-13-middag", "2027-03-13-avond" }, slots.Select(slot => slot.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "ochtend", "middag", "avond" }, slots.Select(slot => slot.Daypart).ToArray());
    }

    [TestMethod]
    [DataRow("2027-03-13", "ochtend", "2027-03-13T07:00:00Z", "2027-03-13T11:00:00Z", DisplayName = "Winter time: 08:00 CET is 07:00 UTC")]
    [DataRow("2027-03-13", "avond", "2027-03-13T16:00:00Z", "2027-03-13T21:00:00Z", DisplayName = "Winter time evening")]
    [DataRow("2027-03-28", "ochtend", "2027-03-28T06:00:00Z", "2027-03-28T10:00:00Z", DisplayName = "The day the clocks go forward: 08:00 is already CEST")]
    [DataRow("2027-07-10", "middag", "2027-07-10T10:00:00Z", "2027-07-10T15:00:00Z", DisplayName = "Summer time: 12:00 CEST is 10:00 UTC")]
    public void StartAndEndAreTheDaypartAtTheVenue(string day, string daypart, string start, string end)
    {
        var date = DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture);
        var part = DaypartCatalog.Find(daypart)!;

        Assert.AreEqual(DateTimeOffset.Parse(start, System.Globalization.CultureInfo.InvariantCulture), part.StartOn(date));
        Assert.AreEqual(DateTimeOffset.Parse(end, System.Globalization.CultureInfo.InvariantCulture), part.EndOn(date));
    }

    [TestMethod]
    public void TheDaypartsAreOchtendMiddagAndAvondInDayOrder()
    {
        CollectionAssert.AreEqual(new[] { "ochtend", "middag", "avond" }, DaypartCatalog.All.Select(part => part.Name).ToArray());
        CollectionAssert.AreEqual(new[] { new TimeOnly(8, 0), new TimeOnly(12, 0), new TimeOnly(17, 0) }, DaypartCatalog.All.Select(part => part.Start).ToArray());
        CollectionAssert.AreEqual(new[] { new TimeOnly(12, 0), new TimeOnly(17, 0), new TimeOnly(22, 0) }, DaypartCatalog.All.Select(part => part.End).ToArray());
    }

    [TestMethod]
    public async Task AWrittenSlotIsReadBackAndFoundByARangeOnItsDate()
    {
        using var harness = new StorageHarness();
        var slot = BookingSlotRecord.For(StorageHarness.Booking())[1];
        harness.Firestore.Seed("booking-slots", slot.Id, JsonNode.Parse(await SlotDocumentWriter.ToContent(slot).ReadAsStringAsync())!["fields"]!.AsObject());

        var taken = await harness.Slots.TakenAsync(Day, Day, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { new TakenDaypart(Day, "middag") }, taken.ToArray());
        using var written = System.Text.Json.JsonDocument.Parse(await SlotDocumentWriter.ToContent(slot).ReadAsStringAsync());
        var document = new FirestoreDocument(slot.Id, "2026-12-12T12:00:00.000001Z", written.RootElement.GetProperty("fields").Clone());
        Assert.AreEqual(slot, SlotDocumentReader.Read(document));
    }

    [TestMethod]
    public async Task OneQueryWithARangeOnDateReadsTheSlotsSortedByDateAndDaypart()
    {
        using var harness = new StorageHarness();
        harness.Firestore.SeedSlot("2027-03-13", "avond");
        harness.Firestore.SeedSlot("2027-03-12", "middag");
        harness.Firestore.SeedSlot("2027-03-13", "ochtend");
        harness.Firestore.SeedSlot("2027-03-14", "ochtend");
        harness.Firestore.SeedSlot("2027-04-01", "ochtend");

        var taken = await harness.Slots.TakenAsync(new DateOnly(2027, 3, 12), new DateOnly(2027, 3, 14), CancellationToken.None);

        CollectionAssert.AreEqual(new[] {
            new TakenDaypart(new DateOnly(2027, 3, 12), "middag"), new TakenDaypart(Day, "ochtend"),
            new TakenDaypart(Day, "avond"), new TakenDaypart(new DateOnly(2027, 3, 14), "ochtend"),
        }, taken.ToArray());
        var query = harness.Firestore.Requests.Single();
        Assert.EndsWith(":runQuery", query.Uri.AbsolutePath);
        StringAssert.Contains(query.Body, "\"collectionId\":\"booking-slots\"");
        StringAssert.Contains(query.Body, "\"fieldPath\":\"date\"");
    }

    [TestMethod]
    public async Task ASlotPastItsExpiryCountsAsGoneBeforeFirestoreHasDeletedIt()
    {
        using var harness = new StorageHarness();
        harness.Firestore.SeedSlot("2027-03-13", "ochtend", expiresAt: "2027-06-04T11:59:59Z");
        harness.Firestore.SeedSlot("2027-03-13", "middag", expiresAt: "2027-06-04T12:00:01Z");

        var taken = await harness.Slots.TakenAsync(Day, Day, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { new TakenDaypart(Day, "middag") }, taken.ToArray());
    }

    [TestMethod]
    public async Task NothingIsTakenWhenThereAreNoSlots()
    {
        using var harness = new StorageHarness();

        Assert.IsEmpty(await harness.Slots.TakenAsync(Day, Day, CancellationToken.None));
    }

    [TestMethod]
    public async Task ASlotWithAnUnknownDaypartIsUnusableEvenWhenItsIdAgrees()
    {
        using var harness = new StorageHarness();
        harness.Firestore.SeedSlot("2027-03-13", "ochtend");
        var fields = harness.Firestore.Fields("booking-slots", "2027-03-13-ochtend");
        fields["daypart"] = JsonNode.Parse("""{"stringValue":"nacht"}""");
        harness.Firestore.Seed("booking-slots", "2027-03-13-nacht", fields);

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Slots.TakenAsync(Day, Day, CancellationToken.None));

        Assert.AreEqual("invalid-response", exception.Category);
    }

    [TestMethod]
    [DataRow("daypart", """{"stringValue":"nacht"}""")]
    [DataRow("date", """{"stringValue":"2027-03-14"}""")]
    [DataRow("start", """{"stringValue":"2027-03-13T07:00:00Z"}""")]
    [DataRow("bookingId", """{"integerValue":"1"}""")]
    public async Task ASlotThatDoesNotHaveTheDocumentedShapeIsUnusable(string field, string value)
    {
        using var harness = new StorageHarness();
        harness.Firestore.SeedSlot("2027-03-13", "ochtend");
        var fields = harness.Firestore.Fields("booking-slots", "2027-03-13-ochtend");
        fields[field] = JsonNode.Parse(value);
        harness.Firestore.Seed("booking-slots", "2027-03-13-ochtend", fields);

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Slots.TakenAsync(Day, Day.AddDays(1), CancellationToken.None));

        Assert.AreEqual("invalid-response", exception.Category);
    }

    [TestMethod]
    public async Task ASlotsFailureIsReportedAsFirestoreBeingUnavailable()
    {
        using var harness = new StorageHarness();
        harness.Firestore.Fail = HttpStatusCode.ServiceUnavailable;

        await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Slots.TakenAsync(Day, Day, CancellationToken.None));
    }
}
