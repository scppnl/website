using System.Net;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BookingEditTests
{
    private const string Id = ManagementApi.FirstId;
    private const string Other = ManagementApi.SecondId;

    private static string Body(string name = "Anne de Vries", string email = "anne@example.org", string date = "2099-06-04",
        string dayparts = "\"ochtend\"", int guests = 10, string remarks = "") => $$"""
        {"name":"{{name}}","organisation":"Koor","email":"{{email}}","phone":"0612345678","building":"klein","groupType":"business",
         "date":"{{date}}","dayparts":[{{dayparts}}],"guests":{{guests}},"remarks":"{{remarks}}"}
        """;

    private static Task<HttpResponseMessage> PutAsync(ManagementApi api, string body, string? ifMatch = null) =>
        api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", body, Id, ifMatch);

    [TestMethod]
    public async Task AnEditReplacesAllDetailsAndRecordsOnlyThatItHappened()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);

        using var response = await PutAsync(api, Body(name: "Anne Jansen", remarks: "Met gitaren"));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = await ManagementApi.DataAsync(response);
        Assert.AreEqual("Anne Jansen", data.GetProperty("renter").GetProperty("name").GetString());
        Assert.AreEqual("Koor", data.GetProperty("renter").GetProperty("organisation").GetString());
        Assert.AreEqual("0612345678", data.GetProperty("renter").GetProperty("phone").GetString());
        Assert.AreEqual("klein", data.GetProperty("building").GetString());
        Assert.AreEqual("business", data.GetProperty("groupType").GetString());
        Assert.AreEqual("Met gitaren", data.GetProperty("remarks").GetString());
        Assert.AreEqual("requested", data.GetProperty("status").GetString(), "An edit does not change the status.");
        var entry = data.GetProperty("history").EnumerateArray().Last();
        Assert.AreEqual("edited", entry.GetProperty("event").GetString());
        Assert.AreEqual(ManagementApi.Karin, entry.GetProperty("by").GetString());
        CollectionAssert.AreEquivalent(new[] { "event", "at", "by" }, entry.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.AreEqual("form", data.GetProperty("source").GetString());
    }

    [TestMethod]
    public async Task TheSameDetailsAgainChangeNothing()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        using var first = await PutAsync(api, Body());
        var revision = (await ManagementApi.DataAsync(first)).GetProperty("revision").GetString();

        using var again = await PutAsync(api, Body());

        Assert.AreEqual(HttpStatusCode.OK, again.StatusCode);
        var data = await ManagementApi.DataAsync(again);
        Assert.AreEqual(revision, data.GetProperty("revision").GetString());
        Assert.AreEqual(2, data.GetProperty("history").GetArrayLength());
    }

    [TestMethod]
    public async Task EditingAnApprovedReservationMovesItsSlots()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, dayparts: ["ochtend"]);

        using var response = await PutAsync(api, Body(date: "2099-06-05", dayparts: "\"middag\",\"avond\""));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        CollectionAssert.AreEqual(new[] { "2099-06-05-avond", "2099-06-05-middag" }, api.SlotIds().ToArray());
        Assert.AreEqual(BookingRetention.ExpiresAt(new DateOnly(2099, 6, 5)), DateTimeOffset.Parse(api.Stored(Id)["expiresAt"]!["timestampValue"]!.GetValue<string>()));
    }

    [TestMethod]
    public async Task EditingIntoADaypartAnotherReservationHoldsIs409()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Other, BookingStatus.Approved, dayparts: ["avond"]);
        await api.SeedAsync(Id, BookingStatus.Approved, dayparts: ["middag"]);

        using var response = await PutAsync(api, Body(dayparts: "\"middag\",\"avond\""));

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("slot-taken", await ManagementApi.ErrorCodeAsync(response));
        Assert.AreEqual(1, api.Stored(Id)["dayparts"]!["arrayValue"]!["values"]!.AsArray().Count);
    }

    [TestMethod]
    public async Task EditingIntoDaypartsWithAGapIs400AndChangesNothing()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, dayparts: ["ochtend"]);

        using var response = await PutAsync(api, Body(dayparts: "\"ochtend\",\"avond\""));

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        var error = (await ManagementApi.ReadAsync(response)).GetProperty("error");
        Assert.IsTrue(error.GetProperty("fields").TryGetProperty("dayparts", out _));
        CollectionAssert.AreEqual(new[] { "2099-06-04-ochtend" }, api.SlotIds().ToArray());
    }

    [TestMethod]
    public async Task EditingIntoConsecutiveDaypartsIsAccepted()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, dayparts: ["avond"]);

        using var response = await PutAsync(api, Body(dayparts: "\"ochtend\",\"middag\",\"avond\""));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task EditingARequestedReservationTakesNoSlots()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);

        (await PutAsync(api, Body(dayparts: "\"ochtend\",\"middag\""))).Dispose();

        Assert.IsEmpty(api.SlotIds());
    }

    [TestMethod]
    public async Task ARejectedReservationKeepsItsRetentionWhenItsDateChanges()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        (await api.SetStatusAsync(Id, "rejected")).Dispose();
        var expiresAt = api.Stored(Id)["expiresAt"]!["timestampValue"]!.GetValue<string>();

        (await PutAsync(api, Body(date: "2099-07-01"))).Dispose();

        Assert.AreEqual(expiresAt, api.Stored(Id)["expiresAt"]!["timestampValue"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task AReservationInThePastCanStillBeEditedWhenItsDateStays()
    {
        await using var api = await ManagementApi.StartAsync();
        var past = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-10).ToString("yyyy-MM-dd");
        await api.SeedAsync(Id, BookingStatus.Completed, date: past);

        using var kept = await PutAsync(api, Body(date: past, guests: 12));
        using var moved = await PutAsync(api, Body(date: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-9).ToString("yyyy-MM-dd")));

        Assert.AreEqual(HttpStatusCode.OK, kept.StatusCode);
        Assert.AreEqual(HttpStatusCode.BadRequest, moved.StatusCode, "A date in the past is refused when it is a new one.");
    }

    [TestMethod]
    public async Task InvalidDetailsAre400WithTheFieldsThatAreWrong()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);

        using var response = await PutAsync(api, Body(name: "", email: "nope", dayparts: "\"nacht\"", guests: 99));

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        var fields = (await ManagementApi.ReadAsync(response)).GetProperty("error").GetProperty("fields").EnumerateObject().Select(field => field.Name).ToArray();
        CollectionAssert.AreEquivalent(new[] { "name", "email", "dayparts", "guests" }, fields);
        Assert.AreEqual(0, api.Firestore.Commits);
    }

    [TestMethod]
    public async Task AnEditWithTextOverItsLimitIs400AndChangesNothing()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);

        using var response = await PutAsync(api, Body(remarks: new string('a', 2001)));

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        var fields = (await ManagementApi.ReadAsync(response)).GetProperty("error").GetProperty("fields").EnumerateObject().Select(field => field.Name).ToArray();
        CollectionAssert.AreEqual(new[] { "remarks" }, fields);
        Assert.AreEqual(0, api.Firestore.Commits);
    }

    [TestMethod]
    public async Task ARequestWithoutIfMatchIs428AndAStaleOneIs412()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        var seen = api.Etag(Id);
        (await PutAsync(api, Body(guests: 11))).Dispose();

        using var missing = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}", Body(), TestTokens.Karin());
        using var stale = await PutAsync(api, Body(guests: 12), seen);

        Assert.AreEqual(HttpStatusCode.PreconditionRequired, missing.StatusCode);
        Assert.AreEqual(HttpStatusCode.PreconditionFailed, stale.StatusCode);
    }

    [TestMethod]
    public async Task AnUnknownReservationIs404()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Put, $"/bookings/{Other}", Body(), TestTokens.Karin(), "\"x\"");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }
}
