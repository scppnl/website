using System.Net;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class ManagerBookingTests
{
    private static string Body(string? status = null, string date = "2099-06-04", string dayparts = "\"ochtend\"") => $$"""
        {"name":"Anne de Vries","email":"anne@example.org","phone":"0612345678","building":"groot","groupType":"family",
         "date":"{{date}}","dayparts":[{{dayparts}}],"guests":10{{(status is null ? "" : $",\"status\":\"{status}\"")}}}
        """;

    [TestMethod]
    public async Task AManagerAddsAReservationByHandWithoutTurnstileOrMail()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body(), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var data = await ManagementApi.DataAsync(response);
        var id = data.GetProperty("id").GetString()!;
        Assert.IsTrue(BookingIdsAreLowercaseUuids(id));
        Assert.AreEqual($"/bookings/{id}", response.Headers.Location!.OriginalString);
        Assert.AreEqual("requested", data.GetProperty("status").GetString());
        Assert.AreEqual("manager", data.GetProperty("source").GetString());
        var entry = data.GetProperty("history")[0];
        Assert.AreEqual("added", entry.GetProperty("event").GetString());
        Assert.AreEqual(ManagementApi.Karin, entry.GetProperty("by").GetString());
        Assert.AreEqual("requested", entry.GetProperty("to").GetString());
        Assert.AreEqual(0, api.Team.Calls, "A reservation a manager added needs no mail to the rental team.");
        Assert.IsEmpty(api.Renter.Sent);
        Assert.IsEmpty(api.SlotIds());
        Assert.IsTrue(api.Stored(id)["teamNotified"]!["booleanValue"]!.GetValue<bool>());
    }

    [TestMethod]
    public async Task AReservationAddedAsApprovedTakesItsDayparts()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body("approved", dayparts: "\"middag\",\"avond\""), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual("approved", (await ManagementApi.DataAsync(response)).GetProperty("status").GetString());
        CollectionAssert.AreEqual(new[] { "2099-06-04-avond", "2099-06-04-middag" }, api.SlotIds().ToArray());
    }

    [TestMethod]
    public async Task AReservationAddedAsApprovedForATakenDaypartIs409AndStoresNothing()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(ManagementApi.FirstId, BookingStatus.Approved);

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body("approved"), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("slot-taken", await ManagementApi.ErrorCodeAsync(response));
        CollectionAssert.AreEqual(new[] { ManagementApi.FirstId }, api.Firestore.Ids(BookingCollections.Bookings).ToArray());
    }

    [TestMethod]
    public async Task ARequestedReservationMayShareADaypartThatIsTaken()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(ManagementApi.FirstId, BookingStatus.Approved);

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body(), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
    }

    [TestMethod]
    [DataRow("completed")]
    [DataRow("rejected")]
    [DataRow("cancelled")]
    [DataRow("maybe")]
    public async Task AReservationCanOnlyBeAddedAsRequestedOrApproved(string status)
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body(status), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [TestMethod]
    public async Task AddingValidatesTheDetailsLikeTheForm()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body(date: "2020-01-01", dayparts: ""), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        var fields = (await ManagementApi.ReadAsync(response)).GetProperty("error").GetProperty("fields").EnumerateObject().Select(field => field.Name).ToArray();
        CollectionAssert.AreEquivalent(new[] { "date", "dayparts" }, fields);
    }

    [TestMethod]
    public async Task APublicVisitorCannotChooseAStatus()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings",
            """{"submissionId":"3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b","turnstileToken":"t","name":"A","email":"a@example.org","building":"groot","groupType":"family","date":"2099-06-04","dayparts":["ochtend"],"guests":10,"status":"approved"}""");

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.IsEmpty(api.Firestore.Ids(BookingCollections.Bookings));
    }

    [TestMethod]
    public async Task ATokenThatIsNotValidIsNeverTreatedAsAPublicSubmission()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body(), TestTokens.Create(new() { Permissions = [ManagementHost.ManagePermission], Lifetime = TimeSpan.FromSeconds(-30), NotBefore = TimeSpan.FromMinutes(-5) }));

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.IsEmpty(api.Firestore.Requests);
    }

    [TestMethod]
    public async Task ASignedInUserWithoutThePermissionIs403()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body(), TestTokens.WithPermissions("access.manage"));

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.IsEmpty(api.Firestore.Requests);
    }

    [TestMethod]
    public async Task AFirestoreFailureIs503()
    {
        await using var api = await ManagementApi.StartAsync();
        api.Firestore.Fail = HttpStatusCode.InternalServerError;

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body(), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    private static bool BookingIdsAreLowercaseUuids(string id) => Guid.TryParse(id, out var guid) && guid.ToString("D") == id;
}
