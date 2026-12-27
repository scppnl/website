using System.Net;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class ManagerBookingTests
{
    private const string SubmissionId = "7d9c6f0a-3b1e-4c58-9a2d-5e4f3a2b1c0d";

    private static string Body(string? status = null, string date = "2099-06-04", string dayparts = "\"ochtend\"", string? submissionId = null, string name = "Anne de Vries") => $$"""
        {"name":"{{name}}","email":"anne@example.org","phone":"0612345678","building":"groot","groupType":"family",
         "date":"{{date}}","dayparts":[{{dayparts}}],"guests":10{{(status is null ? "" : $",\"status\":\"{status}\"")}}{{(submissionId is null ? "" : $",\"submissionId\":\"{submissionId}\"")}}}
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
    public async Task SendingTheSameAdditionAgainStoresNothingTwiceAndAnswersWithTheSameReservation()
    {
        await using var api = await ManagementApi.StartAsync();
        using var first = await api.SendAsync(HttpMethod.Post, "/bookings", Body("approved", submissionId: SubmissionId), TestTokens.Karin());
        var commits = api.Firestore.Commits;

        using var again = await api.SendAsync(HttpMethod.Post, "/bookings", Body("approved", submissionId: SubmissionId), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Created, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.Created, again.StatusCode);
        Assert.AreEqual(SubmissionId, (await ManagementApi.DataAsync(first)).GetProperty("id").GetString());
        Assert.AreEqual(SubmissionId, (await ManagementApi.DataAsync(again)).GetProperty("id").GetString());
        Assert.AreEqual($"/bookings/{SubmissionId}", again.Headers.Location!.OriginalString);
        CollectionAssert.AreEqual(new[] { SubmissionId }, api.Firestore.Ids("booking-requests").ToArray());
        Assert.HasCount(1, api.SlotIds());
        Assert.AreEqual(commits, api.Firestore.Commits, "The retry writes nothing.");
    }

    [TestMethod]
    public async Task ARetryAfterTheReservationWasChangedStillAnswersWithItAsItIsNow()
    {
        await using var api = await ManagementApi.StartAsync();
        (await api.SendAsync(HttpMethod.Post, "/bookings", Body(submissionId: SubmissionId), TestTokens.Karin())).Dispose();
        (await api.SetStatusAsync(SubmissionId, "rejected")).Dispose();

        using var again = await api.SendAsync(HttpMethod.Post, "/bookings", Body(submissionId: SubmissionId), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Created, again.StatusCode);
        Assert.AreEqual("rejected", (await ManagementApi.DataAsync(again)).GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task TheSameSubmissionIdWithOtherDetailsIs409AndChangesNothing()
    {
        await using var api = await ManagementApi.StartAsync();
        (await api.SendAsync(HttpMethod.Post, "/bookings", Body(submissionId: SubmissionId), TestTokens.Karin())).Dispose();
        var commits = api.Firestore.Commits;

        using var other = await api.SendAsync(HttpMethod.Post, "/bookings", Body(submissionId: SubmissionId, name: "Iemand Anders"), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Conflict, other.StatusCode);
        Assert.AreEqual("submission-conflict", await ManagementApi.ErrorCodeAsync(other));
        Assert.AreEqual(commits, api.Firestore.Commits);
        Assert.AreEqual("Anne de Vries", api.Stored(SubmissionId)["renter"]!["mapValue"]!["fields"]!["name"]!["stringValue"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task AnAdditionWithTextOverItsLimitIs400AndStoresNothing()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body(name: new string('a', 201)), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        var fields = (await ManagementApi.ReadAsync(response)).GetProperty("error").GetProperty("fields").EnumerateObject().Select(field => field.Name).ToArray();
        CollectionAssert.AreEqual(new[] { "name" }, fields);
        Assert.IsEmpty(api.Firestore.Ids("booking-requests"));
    }

    [TestMethod]
    public async Task ASubmissionIdThatIsNotALowercaseUuidIs400()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body(submissionId: "ABC"), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.IsEmpty(api.Firestore.Ids("booking-requests"));
    }

    [TestMethod]
    public async Task ASubmissionIdWithATrailingNewlineIs400()
    {
        await using var api = await ManagementApi.StartAsync();

        // `$` in a pattern matches before a final newline: the id would be stored, and the link in the mail would end in %0A.
        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body(submissionId: SubmissionId + "\\n"), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.IsEmpty(api.Firestore.Ids("booking-requests"));
    }

    [TestMethod]
    public async Task AReservationAddedAsApprovedWithWebKeysOnHasItsKeyReadyAndNothingMailed()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body("approved", submissionId: SubmissionId), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var key = (await ManagementApi.DataAsync(response)).GetProperty("webKey");
        Assert.AreEqual("ready", key.GetProperty("status").GetString());
        Assert.AreEqual("none", key.GetProperty("emailStatus").GetString());
        Assert.HasCount(1, bold.Issues);
        Assert.IsEmpty(api.Renter.Sent);
        Assert.IsTrue(api.Stored(SubmissionId).ContainsKey("webKey"), "The key is part of the document the reservation is created with.");

        using var detail = await api.SendAsync(HttpMethod.Get, $"/bookings/{SubmissionId}", token: TestTokens.Karin());
        var stored = (await ManagementApi.DataAsync(detail)).GetProperty("webKey");
        Assert.AreEqual("ready", stored.GetProperty("status").GetString());
        StringAssert.StartsWith(stored.GetProperty("url").GetString(), "https://keys.example.org/");
    }

    [TestMethod]
    public async Task SendingTheSameApprovedAdditionAgainDoesNotIssueASecondKey()
    {
        var bold = new BookingWebKeyProviderStub { Fail = true };
        await using var api = await ManagementApi.StartAsync(bold);
        using var first = await api.SendAsync(HttpMethod.Post, "/bookings", Body("approved", submissionId: SubmissionId), TestTokens.Karin());
        Assert.AreEqual("failed", (await ManagementApi.DataAsync(first)).GetProperty("webKey").GetProperty("status").GetString());
        bold.Fail = false;

        using var again = await api.SendAsync(HttpMethod.Post, "/bookings", Body("approved", submissionId: SubmissionId), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Created, again.StatusCode);
        Assert.HasCount(1, bold.Issues, "A replay stores and issues nothing.");
        Assert.AreEqual("failed", (await ManagementApi.DataAsync(again)).GetProperty("webKey").GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task AReservationAddedAsRequestedOrWithoutWebKeysHasNoKeyScheduled()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        using var requested = await api.SendAsync(HttpMethod.Post, "/bookings", Body("requested", submissionId: SubmissionId), TestTokens.Karin());
        Assert.AreEqual(HttpStatusCode.Created, requested.StatusCode);
        Assert.AreEqual("not-issued", (await ManagementApi.DataAsync(requested)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsEmpty(bold.Issues);

        await using var plain = await ManagementApi.StartAsync();
        using var approved = await plain.SendAsync(HttpMethod.Post, "/bookings", Body("approved"), TestTokens.Karin());
        Assert.AreEqual(HttpStatusCode.Created, approved.StatusCode);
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
    public async Task AReservationAddedWithAGapBetweenItsDaypartsIs400AndStoresNothing()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Post, "/bookings", Body("approved", dayparts: "\"ochtend\",\"avond\""), TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.IsTrue((await ManagementApi.ReadAsync(response)).GetProperty("error").GetProperty("fields").TryGetProperty("dayparts", out _));
        Assert.IsEmpty(api.SlotIds());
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
