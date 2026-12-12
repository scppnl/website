using System.Net;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BookingReadTests
{
    private const string Id = ManagementApi.FirstId;
    private const string Other = ManagementApi.SecondId;
    private const string Third = "33333333-3333-4333-8333-333333333333";

    [TestMethod]
    public async Task TheListIsSortedByDateThenFirstDaypartThenSubmissionTimeThenId()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Third, date: "2099-06-05", dayparts: ["ochtend"]);
        await api.SeedAsync(Other, date: "2099-06-04", dayparts: ["avond"]);
        await api.SeedAsync(Id, date: "2099-06-04", dayparts: ["middag", "avond"]);

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings", token: TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var ids = (await ManagementApi.DataAsync(response)).EnumerateArray().Select(item => item.GetProperty("id").GetString()).ToArray();
        CollectionAssert.AreEqual(new[] { Id, Other, Third }, ids);
    }

    [TestMethod]
    public async Task TheListCanBeFilteredByStatus()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        await api.SeedAsync(Other, BookingStatus.Approved, dayparts: ["avond"]);

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings?status=approved", token: TestTokens.Karin());

        var ids = (await ManagementApi.DataAsync(response)).EnumerateArray().Select(item => item.GetProperty("id").GetString()).ToArray();
        CollectionAssert.AreEqual(new[] { Other }, ids);
    }

    [TestMethod]
    public async Task AnUnknownStatusFilterIs400()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings?status=maybe", token: TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.IsEmpty(api.Firestore.Requests);
    }

    [TestMethod]
    public async Task AnEmptyListIsAnEmptyArray()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings", token: TestTokens.Karin());

        Assert.AreEqual(0, (await ManagementApi.DataAsync(response)).GetArrayLength());
    }

    [TestMethod]
    public async Task AReservationThatHasExpiredIsLeftOutOfTheList()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, date: "2020-01-01");
        await api.SeedAsync(Other);

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings", token: TestTokens.Karin());

        var ids = (await ManagementApi.DataAsync(response)).EnumerateArray().Select(item => item.GetProperty("id").GetString()).ToArray();
        CollectionAssert.AreEqual(new[] { Other }, ids);
    }

    [TestMethod]
    public async Task OneReservationShowsEverythingAManagerNeedsAndItsRevision()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, dayparts: ["ochtend", "middag"]);

        using var response = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = await ManagementApi.DataAsync(response);
        Assert.AreEqual(Id, data.GetProperty("id").GetString());
        Assert.AreEqual("requested", data.GetProperty("status").GetString());
        Assert.AreEqual("form", data.GetProperty("source").GetString());
        Assert.AreEqual("anne@example.org", data.GetProperty("renter").GetProperty("email").GetString());
        Assert.AreEqual("groot", data.GetProperty("building").GetString());
        Assert.AreEqual("2099-06-04", data.GetProperty("date").GetString());
        Assert.AreEqual(2, data.GetProperty("dayparts").GetArrayLength());
        Assert.AreEqual(10, data.GetProperty("guests").GetInt32());
        Assert.AreEqual("2026-12-01T10:00:00Z", data.GetProperty("submittedAt").GetString());
        Assert.AreEqual("submitted", data.GetProperty("history")[0].GetProperty("event").GetString());
        Assert.IsFalse(data.TryGetProperty("statusChange", out _), "Nobody has changed the status yet.");
        Assert.AreEqual($"\"{data.GetProperty("revision").GetString()}\"", api.Etag(Id));
    }

    [TestMethod]
    [DataRow(Other)]
    [DataRow("not-an-id")]
    [DataRow("ABCDEF12-1111-4111-8111-111111111111")]
    public async Task AnUnknownOrInvalidIdIs404(string id)
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Get, $"/bookings/{id}", token: TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    [TestMethod]
    public async Task AnInvalidIdNeverReachesFirestore()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings/..%2fbooking-slots%2fx", token: TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.IsEmpty(api.Firestore.Requests);
    }

    [TestMethod]
    public async Task AFirestoreFailureIs503()
    {
        await using var api = await ManagementApi.StartAsync();
        api.Firestore.Fail = HttpStatusCode.InternalServerError;

        using var list = await api.SendAsync(HttpMethod.Get, "/bookings", token: TestTokens.Karin());
        using var one = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, list.StatusCode);
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, one.StatusCode);
    }

    [TestMethod]
    public async Task AvailabilityStaysAnonymousNextToTheIdRoute()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings/availability?from=2099-06-04&to=2099-06-04");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }
}
