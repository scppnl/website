using System.Net;
using System.Text.Json;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>
/// A reservation that holds its dayparts warns about the pending and approved access requests for a time it keeps members out of.
/// The warning is only that: nothing is changed, and nothing personal about the access request is read or sent.
/// </summary>
[TestClass]
public sealed class AccessConflictTests
{
    private const string Id = ManagementApi.FirstId;
    private const string Other = ManagementApi.SecondId;

    // An ochtend in summer time keeps members out from 07:00 to 13:00 local, which is 05:00Z to 11:00Z.
    private const string Day = "2099-06-04";
    private const string InsideStart = "2099-06-04T07:00:00Z";
    private const string InsideEnd = "2099-06-04T09:00:00Z";

    private static string[] Ids(JsonElement conflicts) => [.. conflicts.EnumerateArray().Select(item => item.GetProperty("requestId").GetString()!)];

    private static async Task<JsonElement> GetAsync(ManagementApi api, string id = Id)
    {
        using var response = await api.SendAsync(HttpMethod.Get, $"/bookings/{id}", token: TestTokens.Karin());
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return await ManagementApi.DataAsync(response);
    }

    private static string AccessRequestQueries(ManagementApi api) =>
        string.Join(' ', api.Firestore.Queries.Where(query => query["from"]![0]!["collectionId"]!.GetValue<string>() == "access-requests").Select(query => query.ToJsonString()));

    [TestMethod]
    [DataRow(BookingStatus.Approved)]
    [DataRow(BookingStatus.Completed)]
    public async Task AReservationThatHoldsItsDaypartsListsThePendingAndApprovedRequestsThatOverlap(BookingStatus status)
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, status, Day);
        api.Firestore.SeedAccessRequest("pending-1", "pending", "2099-06-04T08:00:00Z", "2099-06-04T10:00:00Z");
        api.Firestore.SeedAccessRequest("approved-1", "approved", "2099-06-03T22:00:00Z", "2099-06-04T05:30:00Z");

        var data = await GetAsync(api);

        CollectionAssert.AreEqual(new[] { "approved-1", "pending-1" }, Ids(data.GetProperty("accessConflicts")), "the one that starts first first");
        var first = data.GetProperty("accessConflicts")[0];
        Assert.AreEqual("approved", first.GetProperty("status").GetString());
        Assert.AreEqual("2099-06-03T22:00:00Z", first.GetProperty("start").GetString());
        Assert.AreEqual("2099-06-04T05:30:00Z", first.GetProperty("end").GetString());
        Assert.AreEqual("pending", data.GetProperty("accessConflicts")[1].GetProperty("status").GetString());
        Assert.IsFalse(data.TryGetProperty("accessConflictsUnavailable", out _));
    }

    [TestMethod]
    public async Task AWarningHasOnlyTheIdTheStatusAndThePeriod()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, Day);
        api.Firestore.SeedAccessRequest("pending-1", "pending", InsideStart, InsideEnd);

        var conflict = (await GetAsync(api)).GetProperty("accessConflicts")[0];

        CollectionAssert.AreEquivalent(new[] { "requestId", "status", "start", "end" }, conflict.EnumerateObject().Select(property => property.Name).ToArray());
    }

    [TestMethod]
    [DataRow(BookingStatus.Requested)]
    [DataRow(BookingStatus.Rejected)]
    [DataRow(BookingStatus.Cancelled)]
    public async Task AReservationThatHoldsNothingHasNoWarningAndTheAccessRequestsAreNotRead(BookingStatus status)
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, status, Day);
        api.Firestore.SeedAccessRequest("pending-1", "pending", InsideStart, InsideEnd);

        var data = await GetAsync(api);

        Assert.IsFalse(data.TryGetProperty("accessConflicts", out _));
        Assert.IsFalse(data.TryGetProperty("accessConflictsUnavailable", out _));
        Assert.AreEqual("", AccessRequestQueries(api));
    }

    [TestMethod]
    public async Task AReservationWithoutConflictsHasNoWarning()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, Day);
        // Ending where the blocked period starts, starting where it ends, and a request of the next day.
        api.Firestore.SeedAccessRequest("before", "pending", "2099-06-04T03:00:00Z", "2099-06-04T05:00:00Z");
        api.Firestore.SeedAccessRequest("after", "approved", "2099-06-04T11:00:00Z", "2099-06-04T12:00:00Z");
        api.Firestore.SeedAccessRequest("next-day", "approved", "2099-06-05T07:00:00Z", "2099-06-05T09:00:00Z");

        var data = await GetAsync(api);

        Assert.IsFalse(data.TryGetProperty("accessConflicts", out _));
        Assert.IsFalse(data.TryGetProperty("accessConflictsUnavailable", out _), "Having looked and found nothing is not the same as not having been able to look.");
    }

    [TestMethod]
    public async Task ARejectedAccessRequestIsNoConflict()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, Day);
        api.Firestore.SeedAccessRequest("rejected-1", "rejected", InsideStart, InsideEnd);

        Assert.IsFalse((await GetAsync(api)).TryGetProperty("accessConflicts", out _));
    }

    [TestMethod]
    public async Task AReservationThatIsOverIsNotLookedAt()
    {
        await using var api = await ManagementApi.StartAsync();
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await api.SeedAsync(Id, BookingStatus.Completed, yesterday);
        api.Firestore.SeedAccessRequest("old", "approved", $"{yesterday}T07:00:00Z", $"{yesterday}T09:00:00Z");

        var data = await GetAsync(api);

        Assert.IsFalse(data.TryGetProperty("accessConflicts", out _));
        Assert.AreEqual("", AccessRequestQueries(api), "Nothing can conflict with a time that has passed.");
    }

    [TestMethod]
    public async Task AnAccessRequestThatHasEndedIsLeftOut()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, Day);
        api.Firestore.SeedAccessRequest("old", "approved", "2020-06-04T07:00:00Z", "2020-06-04T09:00:00Z");
        api.Firestore.SeedAccessRequest("open", "approved", InsideStart, InsideEnd);

        CollectionAssert.AreEqual(new[] { "open" }, Ids((await GetAsync(api)).GetProperty("accessConflicts")));
    }

    [TestMethod]
    public async Task EachReservationOfTheListGetsItsOwnWarningsFromOneReadOfTheAccessRequests()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, Day, ["ochtend"]);
        await api.SeedAsync(Other, BookingStatus.Completed, "2099-06-05", ["avond"]);
        await api.SeedAsync(ManagementApi.ThirdId, BookingStatus.Requested, "2099-06-06");
        api.Firestore.SeedAccessRequest("on-the-first", "pending", InsideStart, InsideEnd);
        api.Firestore.SeedAccessRequest("on-the-second", "approved", "2099-06-05T18:00:00Z", "2099-06-05T19:00:00Z");
        api.Firestore.SeedAccessRequest("on-the-third", "approved", "2099-06-06T07:00:00Z", "2099-06-06T09:00:00Z");

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings", token: TestTokens.Karin());

        var items = (await ManagementApi.DataAsync(response)).EnumerateArray().ToDictionary(item => item.GetProperty("id").GetString()!);
        CollectionAssert.AreEqual(new[] { "on-the-first" }, Ids(items[Id].GetProperty("accessConflicts")));
        CollectionAssert.AreEqual(new[] { "on-the-second" }, Ids(items[Other].GetProperty("accessConflicts")));
        Assert.IsFalse(items[ManagementApi.ThirdId].TryGetProperty("accessConflicts", out _), "A reservation that only asks holds nothing yet.");
        Assert.AreEqual(1, api.Firestore.Queries.Count(query => query["from"]![0]!["collectionId"]!.GetValue<string>() == "access-requests"), "One query, whatever the number of reservations or statuses.");
    }

    [TestMethod]
    public async Task ApprovingAReservationShowsTheWarningInTheAnswerAtOnce()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Requested, Day);
        api.Firestore.SeedAccessRequest("pending-1", "pending", InsideStart, InsideEnd);

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, "A warning never stops an approval.");
        var data = await ManagementApi.DataAsync(response);
        Assert.AreEqual("approved", data.GetProperty("status").GetString());
        CollectionAssert.AreEqual(new[] { "pending-1" }, Ids(data.GetProperty("accessConflicts")));
        Assert.IsTrue(api.Firestore.Exists("access-requests", "pending-1"));
        Assert.AreEqual("pending", api.Firestore.Fields("access-requests", "pending-1")["status"]!["stringValue"]!.GetValue<string>(), "Nothing of the access request is changed.");
    }

    [TestMethod]
    public async Task UndoingAnApprovalTakesTheWarningAway()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Requested, Day);
        api.Firestore.SeedAccessRequest("pending-1", "pending", InsideStart, InsideEnd);
        (await api.SetStatusAsync(Id, "approved")).Dispose();

        using var response = await api.SetStatusAsync(Id, "requested");

        Assert.IsFalse((await ManagementApi.DataAsync(response)).TryGetProperty("accessConflicts", out _));
    }

    [TestMethod]
    public async Task AnEditMovesTheWarningWithTheDayparts()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, Day, ["ochtend"]);
        api.Firestore.SeedAccessRequest("in-the-evening", "approved", "2099-06-04T18:00:00Z", "2099-06-04T19:00:00Z");
        Assert.IsFalse((await GetAsync(api)).TryGetProperty("accessConflicts", out _));

        using var response = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", $$"""
            {"name":"Anne de Vries","email":"anne@example.org","phone":"0612345678","building":"groot","groupType":"family",
             "date":"{{Day}}","dayparts":["avond"],"guests":10,"remarks":""}
            """, Id);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        CollectionAssert.AreEqual(new[] { "in-the-evening" }, Ids((await ManagementApi.DataAsync(response)).GetProperty("accessConflicts")));
    }

    [TestMethod]
    public async Task AReservationAddedByHandAsApprovedShowsTheWarningToo()
    {
        await using var api = await ManagementApi.StartAsync();
        api.Firestore.SeedAccessRequest("pending-1", "pending", InsideStart, InsideEnd);

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", $$"""
            {"name":"Anne de Vries","email":"anne@example.org","phone":"0612345678","building":"groot","groupType":"family",
             "date":"{{Day}}","dayparts":["ochtend"],"guests":10,"status":"approved"}
            """, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        CollectionAssert.AreEqual(new[] { "pending-1" }, Ids((await ManagementApi.DataAsync(response)).GetProperty("accessConflicts")));
    }

    [TestMethod]
    public async Task AFailedCheckIsReportedAsUnavailableAndNeverAsNoConflicts()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, Day);
        await api.SeedAsync(Other, BookingStatus.Requested, Day);
        api.Firestore.SeedAccessRequest("pending-1", "pending", InsideStart, InsideEnd);
        api.Firestore.FailQueryWhen = collection => collection == "access-requests";

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings", token: TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, "The reservations are answered all the same.");
        var items = (await ManagementApi.DataAsync(response)).EnumerateArray().ToDictionary(item => item.GetProperty("id").GetString()!);
        Assert.IsTrue(items[Id].GetProperty("accessConflictsUnavailable").GetBoolean());
        Assert.IsFalse(items[Id].TryGetProperty("accessConflicts", out _));
        Assert.IsFalse(items[Other].TryGetProperty("accessConflictsUnavailable", out _), "A reservation that holds nothing has nothing to check.");
    }

    [TestMethod]
    public async Task AFailedCheckDoesNotStopAChange()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Requested, Day);
        api.Firestore.FailQueryWhen = collection => collection == "access-requests";

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = await ManagementApi.DataAsync(response);
        Assert.AreEqual("approved", data.GetProperty("status").GetString());
        Assert.IsTrue(data.GetProperty("accessConflictsUnavailable").GetBoolean());
        Assert.AreEqual(BookingStatus.Approved.ToString().ToLowerInvariant(), api.Stored(Id)["status"]!["stringValue"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task AnAccessRequestOfAnotherShapeIsAFailedCheckNotAMissedConflict()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, Day);
        api.Firestore.SeedAccessRequest("damaged", "pending", InsideStart, InsideEnd, withPeriod: false);
        api.Firestore.SeedAccessRequest("fine", "pending", InsideStart, InsideEnd);

        var data = await GetAsync(api);

        Assert.IsTrue(data.GetProperty("accessConflictsUnavailable").GetBoolean());
        Assert.IsFalse(data.TryGetProperty("accessConflicts", out _), "Warnings of an unreliable read are not shown as if they were complete.");
    }

    [TestMethod]
    public async Task OnlyTheStatusAndThePeriodOfAnAccessRequestAreAskedForAndReceived()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, Day);
        api.Firestore.SeedAccessRequest("pending-1", "pending", InsideStart, InsideEnd);

        using var response = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Karin());

        var queries = api.Firestore.Queries.Where(query => query["from"]![0]!["collectionId"]!.GetValue<string>() == "access-requests").ToList();
        Assert.HasCount(1, queries, "One query, so one snapshot: a decision that changes meanwhile cannot hide a request from two reads.");
        CollectionAssert.AreEquivalent(new[] { "status", "start", "end" },
            queries[0]["select"]!["fields"]!.AsArray().Select(field => field!["fieldPath"]!.GetValue<string>()).ToArray(), "the field mask");
        var filter = queries[0]["where"]!["fieldFilter"]!;
        Assert.AreEqual("IN", filter["op"]!.GetValue<string>());
        CollectionAssert.AreEquivalent(new[] { "pending", "approved" },
            filter["value"]!["arrayValue"]!["values"]!.AsArray().Select(value => value!["stringValue"]!.GetValue<string>()).ToArray());
        var body = await response.Content.ReadAsStringAsync();
        foreach (var secret in new[] { "Geheime", "geheim.example", "voordeur" }) {
            Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [TestMethod]
    public async Task NothingPersonalOfAnAccessRequestIsLogged()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, Day);
        api.Firestore.SeedAccessRequest("pending-1", "pending", InsideStart, InsideEnd);
        api.Firestore.FailQueryWhen = collection => collection == "access-requests";

        Assert.IsTrue((await GetAsync(api)).GetProperty("accessConflictsUnavailable").GetBoolean());

        Assert.DoesNotContain("Geheime", api.Log.Text(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("geheim.example", api.Log.Text(), StringComparison.OrdinalIgnoreCase);
    }
}
