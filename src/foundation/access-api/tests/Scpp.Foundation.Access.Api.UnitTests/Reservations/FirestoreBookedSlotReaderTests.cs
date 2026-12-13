using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.UnitTests.Reservations;

/// <summary>
/// The access API reads the slot documents of the booking API, and only those. The fixture is the one of the booking API's own
/// contract test: when the booking API changes the shape, both tests have to change on purpose, and in its README as well.
/// </summary>
[TestClass]
public sealed class FirestoreBookedSlotReaderTests
{
    private const string BlockedPeriodsOfTheDay = "/access/blocked-periods?from=2027-03-13&to=2027-03-13";

    private static readonly DateOnly Saturday = new(2027, 3, 13);

    private static Task<HttpResponseMessage> GetAsync(AccessTestHost host, string path = BlockedPeriodsOfTheDay) =>
        host.SendWithTokenAsync(HttpMethod.Get, path, TestTokens.Valid());

    private static async Task<string[][]> PeriodsAsync(HttpResponseMessage response)
    {
        var data = await ApiBody.DataAsync(response);
        return [.. data.GetProperty("periods").EnumerateArray().Select(period => new[] { period.GetProperty("start").GetString()!, period.GetProperty("end").GetString()! })];
    }

    [TestMethod]
    public void TheDocumentedSlotDocumentIsRead()
    {
        // As the booking API's SlotDocumentTests writes "2027-03-13-ochtend", with its start and end in UTC.
        using var fields = JsonDocument.Parse("""
            {
              "bookingId": {"stringValue": "3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b"},
              "date": {"stringValue": "2027-03-13"},
              "daypart": {"stringValue": "ochtend"},
              "start": {"timestampValue": "2027-03-13T07:00:00Z"},
              "end": {"timestampValue": "2027-03-13T11:00:00Z"},
              "expiresAt": {"timestampValue": "2027-06-13T22:00:00Z"}
            }
            """);

        var slot = SlotDocumentReader.Read(new FirestoreDocument("2027-03-13-ochtend", "2026-12-12T12:00:00.000001Z", fields.RootElement.Clone()));

        Assert.AreEqual(new BookingSlotDocument(
            DateTimeOffset.Parse("2027-03-13T07:00:00Z"), DateTimeOffset.Parse("2027-03-13T11:00:00Z"), DateTimeOffset.Parse("2027-06-13T22:00:00Z"), "3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b"), slot);
    }

    [TestMethod]
    [DataRow("2027-03-13-middag", "2027-03-13", "ochtend", DisplayName = "the id names another daypart")]
    [DataRow("2027-03-14-ochtend", "2027-03-13", "ochtend", DisplayName = "the id names another day")]
    [DataRow("2027-03-13-nacht", "2027-03-13", "nacht", DisplayName = "a daypart the venue does not have, even when the id agrees")]
    [DataRow("13-03-2027-ochtend", "13-03-2027", "ochtend", DisplayName = "a date in another format, even when the id agrees")]
    public void ASlotThatDoesNotMatchItsIdOrTheVenueIsNotTrusted(string id, string date, string daypart)
    {
        using var fields = JsonDocument.Parse($$"""
            {
              "bookingId": {"stringValue": "3f2b8c1e"},
              "date": {"stringValue": "{{date}}"},
              "daypart": {"stringValue": "{{daypart}}"},
              "start": {"timestampValue": "2027-03-13T07:00:00Z"},
              "end": {"timestampValue": "2027-03-13T11:00:00Z"},
              "expiresAt": {"timestampValue": "2027-06-13T22:00:00Z"}
            }
            """);

        var exception = Assert.ThrowsExactly<FirestoreException>(() =>
            SlotDocumentReader.Read(new FirestoreDocument(id, "2026-12-12T12:00:00.000001Z", fields.RootElement.Clone())));

        Assert.AreEqual("invalid-response", exception.Category);
    }

    [TestMethod]
    public async Task AHeldDaypartBlocksFromAnHourBeforeToAnHourAfterItAndJoinsItsNeighbour()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        host.Cloud.Slots.Add(Saturday, "ochtend", 8, 12);
        host.Cloud.Slots.Add(Saturday, "middag", 12, 17);

        using var response = await GetAsync(host);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        CollectionAssert.AreEqual(new[] { new[] { "2027-03-13T06:00:00Z", "2027-03-13T17:00:00Z" } }, await PeriodsAsync(response), new PeriodComparer());
    }

    [TestMethod]
    public async Task ADaypartInSummerTimeBlocksInClubhouseHours()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        host.Cloud.Slots.Add(new DateOnly(2027, 3, 28), "ochtend", 8, 12);

        using var response = await GetAsync(host, "/access/blocked-periods?from=2027-03-28&to=2027-03-28");

        // 08:00 CEST is 06:00 UTC on the day the clocks go forward: blocked from 07:00 to 13:00 clubhouse time.
        CollectionAssert.AreEqual(new[] { new[] { "2027-03-28T05:00:00Z", "2027-03-28T11:00:00Z" } }, await PeriodsAsync(response), new PeriodComparer());
    }

    [TestMethod]
    public async Task OneQueryReadsOnlyTheSlotsCollectionOverTheDaysAroundThePeriod()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();

        using var response = await GetAsync(host);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var call = host.Cloud.FirestoreCalls.Single();
        Assert.EndsWith(":runQuery", call.Path);
        Assert.AreEqual("Bearer service-account-token", call.Authorization);
        var query = JsonNode.Parse(call.Body)!["structuredQuery"]!;
        Assert.AreEqual(1, query["from"]!.AsArray().Count);
        Assert.AreEqual("booking-slots", query["from"]![0]!["collectionId"]!.GetValue<string>());
        var bounds = query["where"]!["compositeFilter"]!["filters"]!.AsArray()
            .ToDictionary(filter => filter!["fieldFilter"]!["op"]!.GetValue<string>(), filter => filter!["fieldFilter"]!["value"]!["referenceValue"]!.GetValue<string>());
        Assert.IsTrue(query["where"]!["compositeFilter"]!["filters"]!.AsArray().All(filter => filter!["fieldFilter"]!["field"]!["fieldPath"]!.GetValue<string>() == "__name__"),
            "a slot is selected by its id, so one that lacks a field is still read");
        // The day asked for is the 13th; the period read is that day plus an hour on each side (the 12th at 23:00 to the 14th at
        // 01:00), and the query reaches a day further each way, so that the hour of margin at midnight is caught: from the 11th up
        // to, not including, the 16th, which takes in every daypart of the 15th.
        const string Collection = "projects/test-project/databases/(default)/documents/booking-slots/";
        Assert.AreEqual(Collection + "2027-03-11", bounds["GREATER_THAN_OR_EQUAL"]);
        Assert.AreEqual(Collection + "2027-03-16", bounds["LESS_THAN"]);
        Assert.DoesNotContain("booking-requests", call.Body);
        Assert.DoesNotContain("booking-requests", call.Path);
        Assert.AreEqual(1, host.Cloud.MetadataRequests);
        Assert.AreEqual("https://www.googleapis.com/auth/datastore", host.Cloud.MetadataScopes.Single());
    }

    [TestMethod]
    [DataRow("2000-01-01", "1999-12-30", "2000-01-04")]
    [DataRow("2999-12-31", "2999-12-29", "3000-01-03")]
    public async Task TheDaysAtTheEdgesOfWhatCanBeAskedForAreQueriedWithoutOverflowing(string day, string firstId, string beforeId)
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();

        using var response = await GetAsync(host, $"/access/blocked-periods?from={day}&to={day}");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var filters = JsonNode.Parse(host.Cloud.FirestoreCalls.Single().Body)!["structuredQuery"]!["where"]!["compositeFilter"]!["filters"]!.AsArray();
        Assert.EndsWith("/" + firstId, filters[0]!["fieldFilter"]!["value"]!["referenceValue"]!.GetValue<string>());
        Assert.EndsWith("/" + beforeId, filters[1]!["fieldFilter"]!["value"]!["referenceValue"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task ADaypartOfTheDayBeforeThatEndsAtTheStartOfTheMarginDoesNotBlock()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        host.Cloud.Slots.Add(Saturday.AddDays(-1), "avond", 17, 22);
        host.Cloud.Slots.Add(Saturday.AddDays(1), "ochtend", 8, 12);

        using var response = await GetAsync(host);

        Assert.IsEmpty(await PeriodsAsync(response), "the evening before is blocked until 23:00 and the morning after from 07:00");
    }

    [TestMethod]
    public async Task ASlotPastItsExpiryCountsAsGoneBeforeFirestoreHasDeletedIt()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        host.Cloud.Slots.Add("2027-03-13", "ochtend", FakeBookedSlots.At(2027, 3, 13, 8), FakeBookedSlots.At(2027, 3, 13, 12), DateTimeOffset.UtcNow.AddMinutes(-1));
        host.Cloud.Slots.Add("2027-03-13", "avond", FakeBookedSlots.At(2027, 3, 13, 17), FakeBookedSlots.At(2027, 3, 13, 22), DateTimeOffset.UtcNow.AddMinutes(1));

        using var response = await GetAsync(host);

        CollectionAssert.AreEqual(new[] { new[] { "2027-03-13T15:00:00Z", "2027-03-13T22:00:00Z" } }, await PeriodsAsync(response), new PeriodComparer());
    }

    [TestMethod]
    public async Task ARequestOverlappingAHeldDaypartIsRefusedAndOneNextToItIsStored()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        var day = DaysAhead(10);
        host.Cloud.Slots.Add(day, "middag", 12, 17);
        var token = TestTokens.Valid();
        string Submit(int startHour, int endHour, int endMinute = 0) => AccessTestHost.SubmitJson(
            FakeBookedSlots.At(day.Year, day.Month, day.Day, startHour), FakeBookedSlots.At(day.Year, day.Month, day.Day, endHour, endMinute) - FakeBookedSlots.At(day.Year, day.Month, day.Day, startHour));

        using var inside = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", token, Submit(13, 15));
        using var intoTheMargin = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", token, Submit(9, 11, 30));
        using var allowed = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", token, Submit(8, 11));

        Assert.AreEqual(HttpStatusCode.Conflict, inside.StatusCode);
        Assert.AreEqual("period-reserved", (await ApiBody.ErrorAsync(inside)).GetProperty("code").GetString());
        Assert.AreEqual(HttpStatusCode.Conflict, intoTheMargin.StatusCode);
        Assert.AreEqual(HttpStatusCode.Created, allowed.StatusCode, "ends at 11:00, exactly where the margin of the middag starts");
        Assert.AreEqual(1, host.Cloud.Writes, "only the free period is stored");
    }

    [TestMethod]
    [DataRow("daypart", """{"stringValue":"nacht"}""")]
    [DataRow("date", "{\"stringValue\":\"$NEXTDAY\"}")]
    [DataRow("start", """{"stringValue":"2027-03-13T07:00:00Z"}""")]
    [DataRow("end", "{\"timestampValue\":\"$BEFORESTART\"}")]
    [DataRow("bookingId", """{"integerValue":"1"}""")]
    [DataRow("expiresAt", """{"nullValue":null}""")]
    public async Task ASlotThatDoesNotHaveTheDocumentedShapeFailsClosedWithNothingStored(string field, string value)
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        var day = DaysAhead(10);
        host.Cloud.Slots.Add(day, "ochtend", 8, 12);
        var date = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        // A date that disagrees with the id, and an end before the start, both read at the venue's day.
        value = value.Replace("$NEXTDAY", day.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("$BEFORESTART", FakeBookedSlots.At(day.Year, day.Month, day.Day, 7).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        host.Cloud.Slots.Fields($"{date}-ochtend")[field] = JsonNode.Parse(value);

        using var listing = await GetAsync(host, $"/access/blocked-periods?from={date}&to={date}");
        using var submit = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid(),
            AccessTestHost.SubmitJson(FakeBookedSlots.At(day.Year, day.Month, day.Day, 13), TimeSpan.FromHours(2)));

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, listing.StatusCode);
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, submit.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes, "nothing is stored");
        Assert.IsEmpty(host.Gmail.Mail);
        Assert.Contains("FailureCategory=\"invalid-response\"", host.LogText());
    }

    [TestMethod]
    public async Task ASlotWithoutItsDateIsStillSelectedAndFailsClosedWithNothingStored()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        var day = DaysAhead(10);
        host.Cloud.Slots.Add(day, "ochtend", 8, 12);
        var date = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        // The booking API's availability would not show this daypart as free either: it is a daypart that is held, whatever is missing.
        host.Cloud.Slots.Fields($"{date}-ochtend").Remove("date");

        using var listing = await GetAsync(host, $"/access/blocked-periods?from={date}&to={date}");
        using var submit = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid(),
            AccessTestHost.SubmitJson(FakeBookedSlots.At(day.Year, day.Month, day.Day, 9), TimeSpan.FromHours(1)));

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, listing.StatusCode);
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, submit.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes, "nothing is stored");
        Assert.Contains("FailureCategory=\"invalid-response\"", host.LogText());
    }

    [TestMethod]
    [DataRow("ochtend", 17, 22, DisplayName = "an ochtend that holds the evening")]
    [DataRow("middag", 8, 12, DisplayName = "a middag that holds the morning")]
    [DataRow("avond", 17, 23, DisplayName = "an avond that ends an hour late")]
    [DataRow("ochtend", 7, 12, DisplayName = "an ochtend that starts an hour early")]
    public async Task ASlotWhoseTimesAreNotThoseOfItsDaypartFailsClosedWithNothingStored(string daypart, int startHour, int endHour)
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        var day = DaysAhead(10);
        host.Cloud.Slots.Add(day, daypart, startHour, endHour);
        var date = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        using var listing = await GetAsync(host, $"/access/blocked-periods?from={date}&to={date}");
        using var submit = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid(),
            AccessTestHost.SubmitJson(FakeBookedSlots.At(day.Year, day.Month, day.Day, 9), TimeSpan.FromHours(1)));

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, listing.StatusCode, "the booking API shows the daypart as held, so it is not blocked somewhere else");
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, submit.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes, "nothing is stored");
        Assert.Contains("FailureCategory=\"invalid-response\"", host.LogText());
    }

    [TestMethod]
    [DataRow("2027-03-13", "ochtend", "2027-03-13T07:00:00Z", "2027-03-13T11:00:00Z", DisplayName = "winter time")]
    [DataRow("2027-03-28", "ochtend", "2027-03-28T06:00:00Z", "2027-03-28T10:00:00Z", DisplayName = "the day summer time starts")]
    [DataRow("2027-10-31", "avond", "2027-10-31T16:00:00Z", "2027-10-31T21:00:00Z", DisplayName = "the day summer time ends")]
    [DataRow("2027-07-10", "middag", "2027-07-10T10:00:00Z", "2027-07-10T15:00:00Z", DisplayName = "summer time")]
    public void TheHoursOfADaypartAreThoseOfAmsterdamOnThatDay(string date, string daypart, string start, string end)
    {
        using var fields = JsonDocument.Parse($$"""
            {
              "bookingId": {"stringValue": "3f2b8c1e"},
              "date": {"stringValue": "{{date}}"},
              "daypart": {"stringValue": "{{daypart}}"},
              "start": {"timestampValue": "{{start}}"},
              "end": {"timestampValue": "{{end}}"},
              "expiresAt": {"timestampValue": "2028-01-01T00:00:00Z"}
            }
            """);

        var slot = SlotDocumentReader.Read(new FirestoreDocument($"{date}-{daypart}", "2026-12-12T12:00:00.000001Z", fields.RootElement.Clone()));

        Assert.AreEqual(DateTimeOffset.Parse(start), slot.Start);
        Assert.AreEqual(DateTimeOffset.Parse(end), slot.End);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.ServiceUnavailable)]
    [DataRow(HttpStatusCode.Forbidden)]
    [DataRow(HttpStatusCode.InternalServerError)]
    public async Task WhenFirestoreRefusesTheSlotsCannotBeReadAndNothingIsStored(HttpStatusCode status)
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        host.Cloud.FirestoreAnswers(status, status);

        using var listing = await GetAsync(host);
        using var submit = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, listing.StatusCode);
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, submit.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.Contains("FailureCategory=\"provider-error\"", host.LogText());
    }

    [TestMethod]
    public async Task WhenFirestoreCannotBeReachedTheSlotsCannotBeReadAndNothingIsStored()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        host.Cloud.FirestoreFailure = new HttpRequestException("down");

        using var submit = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, submit.StatusCode);
        Assert.AreEqual("unavailable", (await ApiBody.ErrorAsync(submit)).GetProperty("code").GetString());
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.Contains("FailureCategory=\"network\"", host.LogText());
    }

    [TestMethod]
    public async Task WhenTheMetadataServerGivesNoTokenTheSlotsCannotBeReadAndNothingIsStored()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        host.Cloud.MetadataStatus = HttpStatusCode.ServiceUnavailable;

        using var submit = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, submit.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.Contains("FailureCategory=\"provider-error\"", host.LogText());
    }

    [TestMethod]
    public async Task TheLogsHoldNeitherTheSlotsNorTheBooking()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        host.Cloud.Slots.Add(Saturday, "ochtend", 8, 12);
        host.Cloud.Slots.Fields("2027-03-13-ochtend")["daypart"] = JsonNode.Parse("""{"stringValue":"nacht"}""");

        using var listing = await GetAsync(host);

        var log = host.LogText();
        Assert.DoesNotContain("3f2b8c1e", log, "no booking id");
        Assert.DoesNotContain("2027-03-13", log);
    }

    private static DateOnly DaysAhead(int days) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow.AddDays(days), TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam")).DateTime);

    private sealed class PeriodComparer : System.Collections.IComparer
    {
        public int Compare(object? x, object? y) => x is string[] left && y is string[] right && left.SequenceEqual(right) ? 0 : 1;
    }
}
