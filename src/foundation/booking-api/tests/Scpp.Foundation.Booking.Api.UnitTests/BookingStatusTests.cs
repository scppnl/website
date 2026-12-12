using System.Net;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BookingStatusTests
{
    private const string Id = ManagementApi.FirstId;
    private const string Other = ManagementApi.SecondId;

    [TestMethod]
    public async Task ApprovingARequestStoresItTakesItsDaypartsAndRecordsWhoDidIt()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, dayparts: ["ochtend", "middag"]);
        var before = api.Etag(Id);

        using var response = await api.SetStatusAsync(Id, "approved", "Akkoord met de datum");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = await ManagementApi.DataAsync(response);
        Assert.AreEqual("approved", data.GetProperty("status").GetString());
        Assert.AreNotEqual(before.Trim('"'), data.GetProperty("revision").GetString());
        var change = data.GetProperty("statusChange");
        Assert.AreEqual(ManagementApi.Karin, change.GetProperty("by").GetString());
        Assert.AreEqual("Akkoord met de datum", change.GetProperty("comment").GetString());
        Assert.IsFalse(change.GetProperty("notified").GetBoolean());
        CollectionAssert.AreEqual(new[] { "2099-06-04-middag", "2099-06-04-ochtend" }, api.SlotIds().ToArray());
        Assert.AreEqual("approved", api.StoredStatus(Id));
        Assert.AreEqual(1, api.Firestore.Commits, "The booking and its slots are stored in one commit.");
        Assert.IsEmpty(api.Renter.Sent, "Nobody is mailed unless the manager asks for it.");
    }

    [TestMethod]
    public async Task TheHistoryNamesTheChangeWithoutAnythingTheRenterWrote()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);

        using var response = await api.SetStatusAsync(Id, "rejected", "Al verhuurd");

        var history = (await ManagementApi.DataAsync(response)).GetProperty("history");
        Assert.AreEqual(2, history.GetArrayLength());
        var entry = history[1];
        Assert.AreEqual("status-changed", entry.GetProperty("event").GetString());
        Assert.AreEqual("requested", entry.GetProperty("from").GetString());
        Assert.AreEqual("rejected", entry.GetProperty("to").GetString());
        Assert.IsFalse(entry.TryGetProperty("notified", out _), "No mail was asked for.");
    }

    [TestMethod]
    public async Task RepeatingAChangeAfterAnEditIsRefusedAndMailsNobody()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        api.Renter.Accepted = false;
        (await api.SetStatusAsync(Id, "approved", "Voor de oude huurder", notify: true)).Dispose();
        api.Renter.Accepted = true;
        // The edit gives the reservation another renter, with another mailbox.
        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", """
            {"name":"Nieuwe Huurder","email":"nieuw@example.org","building":"klein","groupType":"business","date":"2099-06-04","dayparts":["ochtend"],"guests":10}
            """, Id);
        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);

        using var repeat = await api.SetStatusAsync(Id, "approved", "Voor de oude huurder", notify: true);

        Assert.AreEqual(HttpStatusCode.Conflict, repeat.StatusCode);
        Assert.AreEqual("transition-not-allowed", await ManagementApi.ErrorCodeAsync(repeat));
        Assert.AreEqual(1, api.Renter.Sent.Count, "Only the first attempt, which was not accepted.");
    }

    [TestMethod]
    public async Task AnAcceptedMailIsReportedAsAcceptedEvenWhenTheHistoryCannotBeUpdated()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        // The change itself is one commit; only the mark that the mail went out is a separate write.
        api.Firestore.FailWhen = (method, _) => method == HttpMethod.Patch;

        using var response = await api.SetStatusAsync(Id, "approved", "Welkom", notify: true);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = await ManagementApi.DataAsync(response);
        Assert.IsTrue(data.GetProperty("statusChange").GetProperty("notified").GetBoolean(), "The page must not offer to send it again.");
        Assert.IsTrue(data.GetProperty("history").EnumerateArray().Last().GetProperty("notified").GetBoolean());
        Assert.AreEqual(1, api.Renter.Sent.Count);
        Assert.AreEqual("approved", api.StoredStatus(Id));
    }

    [TestMethod]
    public async Task AChangeWithoutMailKeepsNoNotifiedWhenTheBookingIsReadAgain()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        (await api.SetStatusAsync(Id, "approved", "Alleen voor intern gebruik")).Dispose();

        using var response = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Karin());

        var history = (await ManagementApi.DataAsync(response)).GetProperty("history");
        Assert.IsFalse(history[0].TryGetProperty("notified", out _));
        Assert.IsFalse(history[1].TryGetProperty("notified", out _), "No mail was asked for, so there is no failed mail to retry.");
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("W/\"x\"")]
    [DataRow("*")]
    [DataRow("\"a\", \"b\"")]
    [DataRow("unquoted")]
    public async Task ARequestWithoutAUsableIfMatchIsRefusedWith428(string? ifMatch)
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        var requests = api.Firestore.Requests.Count;

        using var response = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/status", """{"status":"approved"}""", TestTokens.Karin(), ifMatch);

        Assert.AreEqual(HttpStatusCode.PreconditionRequired, response.StatusCode);
        Assert.AreEqual("precondition-required", await ManagementApi.ErrorCodeAsync(response));
        Assert.AreEqual(requests, api.Firestore.Requests.Count);
        Assert.AreEqual("requested", api.StoredStatus(Id));
    }

    [TestMethod]
    public async Task AStaleRevisionIsRefusedWith412AndNothingChanges()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        var seen = api.Etag(Id);
        (await api.SetStatusAsync(Id, "approved")).Dispose();

        using var response = await api.SetStatusAsync(Id, "cancelled", ifMatch: seen);

        Assert.AreEqual(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.AreEqual("precondition-failed", await ManagementApi.ErrorCodeAsync(response));
        Assert.AreEqual("approved", api.StoredStatus(Id));
    }

    [TestMethod]
    public async Task AChangeThatIsRacedByAnotherWriteIsRefusedWith412()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        var seen = api.Etag(Id);
        api.Firestore.BeforeNextCommit = () => api.Firestore.Seed(BookingCollections.Bookings, Id, api.Firestore.Fields(BookingCollections.Bookings, Id));

        using var response = await api.SetStatusAsync(Id, "approved", ifMatch: seen);

        Assert.AreEqual(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.AreEqual("requested", api.StoredStatus(Id));
        Assert.IsEmpty(api.SlotIds(), "A change that did not go through holds no daypart.");
    }

    [TestMethod]
    [DataRow(Id + "x")]
    [DataRow("ABCDEF12-1111-4111-8111-111111111111")]
    [DataRow("..%2f..")]
    [DataRow(Other)]
    public async Task AnUnknownOrInvalidIdIs404(string id)
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);

        using var response = await api.SendAsync(HttpMethod.Put, $"/bookings/{id}/status", """{"status":"approved"}""", TestTokens.Karin(), "\"x\"");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    [TestMethod]
    public async Task AReservationThatHasExpiredIsGone()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, date: "2020-01-01");

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    [TestMethod]
    [DataRow("""{}""")]
    [DataRow("""{"status":null}""")]
    [DataRow("""{"status":"approved","comment":"{COMMENT}"}""")]
    public async Task InvalidInputIs400(string body)
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);

        using var response = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}/status", body.Replace("{COMMENT}", new string('x', 1001)), Id);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual("validation-failed", await ManagementApi.ErrorCodeAsync(response));
        Assert.AreEqual("requested", api.StoredStatus(Id));
    }

    [TestMethod]
    public async Task AnUnknownStatusNameIs400()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);

        using var response = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}/status", """{"status":"maybe"}""", Id);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [TestMethod]
    [DataRow(BookingStatus.Requested, "approved")]
    [DataRow(BookingStatus.Requested, "rejected")]
    [DataRow(BookingStatus.Requested, "cancelled")]
    [DataRow(BookingStatus.Approved, "completed")]
    [DataRow(BookingStatus.Approved, "cancelled")]
    [DataRow(BookingStatus.Completed, "cancelled")]
    public async Task TheForwardMovesAreAllowed(BookingStatus from, string to)
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, from);

        using var response = await api.SetStatusAsync(Id, to);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(to, api.StoredStatus(Id));
    }

    [TestMethod]
    [DataRow(BookingStatus.Requested, "completed")]
    [DataRow(BookingStatus.Rejected, "approved")]
    [DataRow(BookingStatus.Rejected, "cancelled")]
    [DataRow(BookingStatus.Cancelled, "approved")]
    [DataRow(BookingStatus.Cancelled, "requested")]
    [DataRow(BookingStatus.Completed, "approved")]
    [DataRow(BookingStatus.Completed, "requested")]
    [DataRow(BookingStatus.Approved, "requested")]
    [DataRow(BookingStatus.Approved, "rejected")]
    [DataRow(BookingStatus.Requested, "requested")]
    public async Task AnyOtherMoveIs409AndNothingChanges(BookingStatus from, string to)
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, from);
        var slots = api.SlotIds().ToArray();

        using var response = await api.SetStatusAsync(Id, to);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("transition-not-allowed", await ManagementApi.ErrorCodeAsync(response));
        CollectionAssert.AreEqual(slots, api.SlotIds().ToArray());
        Assert.AreEqual(0, api.Firestore.Commits);
    }

    [TestMethod]
    public async Task ApprovingADaypartThatAnotherReservationHoldsIs409AndNamesTheDayparts()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Other, BookingStatus.Approved, dayparts: ["middag"]);
        await api.SeedAsync(Id, dayparts: ["ochtend", "middag"]);

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        var error = (await ManagementApi.ReadAsync(response)).GetProperty("error");
        Assert.AreEqual("slot-taken", error.GetProperty("code").GetString());
        CollectionAssert.AreEqual(new[] { "middag" }, error.GetProperty("fields").GetProperty("dayparts").EnumerateArray().Select(part => part.GetString()).ToArray());
        Assert.AreEqual("requested", api.StoredStatus(Id));
        CollectionAssert.AreEqual(new[] { "2099-06-04-middag" }, api.SlotIds().ToArray(), "The free daypart is not taken either: all or nothing.");
    }

    [TestMethod]
    public async Task ASlotThatHasRunOutDoesNotBlockAnApproval()
    {
        await using var api = await ManagementApi.StartAsync();
        api.Firestore.SeedSlot("2099-06-04", "ochtend", "2020-01-01T00:00:00Z");
        await api.SeedAsync(Id);

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var slot = api.Firestore.Fields(BookingCollections.Slots, "2099-06-04-ochtend");
        Assert.AreEqual(Id, slot["bookingId"]!["stringValue"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task TwoApprovalsForOneDaypartHaveExactlyOneWinner()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        await api.SeedAsync(Other);

        using var first = await api.SetStatusAsync(Id, "approved");
        using var second = await api.SetStatusAsync(Other, "approved");

        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.Conflict, second.StatusCode);
        Assert.AreEqual("slot-taken", await ManagementApi.ErrorCodeAsync(second));
        Assert.AreEqual("requested", api.StoredStatus(Other));
        Assert.AreEqual(Id, api.Firestore.Fields(BookingCollections.Slots, "2099-06-04-ochtend")["bookingId"]!["stringValue"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task AnApprovalThatIsRacedForItsDaypartLosesWith409AndStoresNothing()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        // Another manager approves a different booking for the daypart after this request has looked and before it commits.
        api.Firestore.BeforeNextCommit = () => api.Firestore.SeedSlot("2099-06-04", "ochtend");

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("slot-taken", await ManagementApi.ErrorCodeAsync(response));
        Assert.AreEqual("requested", api.StoredStatus(Id));
        Assert.AreEqual(1, api.Firestore.Commits, "The second attempt looked again, saw the daypart is taken, and did not commit.");
    }

    [TestMethod]
    public async Task CancellingReleasesTheSlotsAndKeepsTheReservationThreeMonthsFromThatDay()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved, dayparts: ["ochtend", "avond"]);

        using var response = await api.SetStatusAsync(Id, "cancelled");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsEmpty(api.SlotIds());
        Assert.AreEqual(BookingRetention.ExpiresAt(VenueTime.DayOf(DateTimeOffset.UtcNow)), ExpiresAt(api, Id));
    }

    [TestMethod]
    public async Task RejectingAlsoKeepsTheReservationThreeMonthsFromThatDay()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);

        (await api.SetStatusAsync(Id, "rejected")).Dispose();

        Assert.AreEqual(BookingRetention.ExpiresAt(VenueTime.DayOf(DateTimeOffset.UtcNow)), ExpiresAt(api, Id));
    }

    [TestMethod]
    public async Task ASlotThatNamesAnotherBookingIsLeftAloneWhenTheReservationLetsGo()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved);
        api.Firestore.SeedSlot("2099-06-04", "ochtend");

        using var response = await api.SetStatusAsync(Id, "cancelled");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        CollectionAssert.AreEqual(new[] { "2099-06-04-ochtend" }, api.SlotIds().ToArray());
    }

    [TestMethod]
    public async Task CompletingKeepsTheSlots()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved);

        (await api.SetStatusAsync(Id, "completed")).Dispose();

        CollectionAssert.AreEqual(new[] { "2099-06-04-ochtend" }, api.SlotIds().ToArray());
    }

    [TestMethod]
    public async Task TheLatestChangeCanBeUndoneAndAnUndoIsRecordedAsSuch()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        (await api.SetStatusAsync(Id, "approved")).Dispose();

        using var response = await api.SetStatusAsync(Id, "requested", "Per ongeluk");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = await ManagementApi.DataAsync(response);
        Assert.AreEqual("requested", data.GetProperty("status").GetString());
        var entry = data.GetProperty("history").EnumerateArray().Last();
        Assert.AreEqual("undone", entry.GetProperty("event").GetString());
        Assert.AreEqual("approved", entry.GetProperty("from").GetString());
        Assert.AreEqual("requested", entry.GetProperty("to").GetString());
        Assert.IsEmpty(api.SlotIds(), "Undoing an approval gives the dayparts back.");
    }

    [TestMethod]
    public async Task UndoingACancellationRetakesTheSlotsAndRestoresTheRetention()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved);
        (await api.SetStatusAsync(Id, "cancelled")).Dispose();

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        CollectionAssert.AreEqual(new[] { "2099-06-04-ochtend" }, api.SlotIds().ToArray());
        Assert.AreEqual(BookingRetention.ExpiresAt(new DateOnly(2099, 6, 4)), ExpiresAt(api, Id));
    }

    [TestMethod]
    public async Task UndoingIntoADaypartThatIsGoneIs409()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved);
        (await api.SetStatusAsync(Id, "cancelled")).Dispose();
        await api.SeedAsync(Other, BookingStatus.Approved);

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("slot-taken", await ManagementApi.ErrorCodeAsync(response));
        Assert.AreEqual("cancelled", api.StoredStatus(Id));
    }

    [TestMethod]
    public async Task OnlyTheLatestChangeCanBeUndone()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        (await api.SetStatusAsync(Id, "approved")).Dispose();
        (await api.SetStatusAsync(Id, "completed")).Dispose();

        using var back = await api.SetStatusAsync(Id, "requested");

        Assert.AreEqual(HttpStatusCode.Conflict, back.StatusCode, "The change before the latest one cannot be taken back.");
        using var latest = await api.SetStatusAsync(Id, "approved");
        Assert.AreEqual(HttpStatusCode.OK, latest.StatusCode);
    }

    [TestMethod]
    public async Task AnUndoCannotBeUndoneAgain()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        (await api.SetStatusAsync(Id, "approved")).Dispose();
        (await api.SetStatusAsync(Id, "requested")).Dispose();

        using var again = await api.SetStatusAsync(Id, "approved");

        // Approving again is an ordinary forward move, which is allowed; the undo itself is not repeatable.
        Assert.AreEqual(HttpStatusCode.OK, again.StatusCode);
        Assert.AreEqual("status-changed", (await ManagementApi.DataAsync(again)).GetProperty("history").EnumerateArray().Last().GetProperty("event").GetString());
    }

    [TestMethod]
    public async Task AnEditEndsTheChanceToUndo()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        (await api.SetStatusAsync(Id, "rejected")).Dispose();
        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", EditBody(guests: 20), Id);
        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);

        using var response = await api.SetStatusAsync(Id, "requested");

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("transition-not-allowed", await ManagementApi.ErrorCodeAsync(response));
    }

    [TestMethod]
    public async Task RepeatingTheSameChangeChangesNothing()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        using var first = await api.SetStatusAsync(Id, "approved", "Akkoord");
        var revision = (await ManagementApi.DataAsync(first)).GetProperty("revision").GetString();
        var commits = api.Firestore.Commits;

        using var again = await api.SetStatusAsync(Id, "approved", "Akkoord");

        Assert.AreEqual(HttpStatusCode.OK, again.StatusCode);
        var data = await ManagementApi.DataAsync(again);
        Assert.AreEqual(revision, data.GetProperty("revision").GetString());
        Assert.AreEqual(2, data.GetProperty("history").GetArrayLength());
        Assert.AreEqual(commits, api.Firestore.Commits);
    }

    [TestMethod]
    public async Task TheSameStatusWithAnotherCommentIsNotARepeat()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        (await api.SetStatusAsync(Id, "approved", "Akkoord")).Dispose();

        using var response = await api.SetStatusAsync(Id, "approved", "Iets anders");

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
    }

    [TestMethod]
    public async Task AReservationAddedAsApprovedCannotBeApprovedAgain()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
    }

    [TestMethod]
    public async Task NotifyingMailsTheRenterOnceAndRecordsIt()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);

        using var response = await api.SetStatusAsync(Id, "approved", "Welkom", notify: true);

        var data = await ManagementApi.DataAsync(response);
        Assert.IsTrue(data.GetProperty("statusChange").GetProperty("notified").GetBoolean());
        Assert.IsTrue(data.GetProperty("history").EnumerateArray().Last().GetProperty("notified").GetBoolean());
        var mail = api.Renter.Sent.Single();
        Assert.AreEqual(Id, mail.Booking.Id);
        Assert.AreEqual(BookingStatus.Approved, mail.Booking.Status);
        Assert.AreEqual("Welkom", mail.Comment);
        Assert.IsFalse(mail.IsUndo);
        Assert.AreEqual(0, api.Team.Calls, "The rental team is not mailed about its own changes.");
    }

    [TestMethod]
    public async Task AMailThatFailsLeavesTheChangeStoredAndNotNotified()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        api.Renter.Accepted = false;

        using var response = await api.SetStatusAsync(Id, "approved", notify: true);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = await ManagementApi.DataAsync(response);
        Assert.AreEqual("approved", data.GetProperty("status").GetString());
        Assert.IsFalse(data.GetProperty("statusChange").GetProperty("notified").GetBoolean());
        Assert.IsFalse(data.GetProperty("history").EnumerateArray().Last().GetProperty("notified").GetBoolean(), "A mail was asked for and not accepted.");
        Assert.AreEqual(1, api.Renter.Sent.Count, "One attempt per change.");
    }

    [TestMethod]
    public async Task RepeatingAChangeWithNotifyMailsAgainUntilTheMailIsAccepted()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        api.Renter.Accepted = false;
        using var first = await api.SetStatusAsync(Id, "approved", notify: true);
        api.Renter.Accepted = true;

        using var retry = await api.SetStatusAsync(Id, "approved", notify: true);
        using var third = await api.SetStatusAsync(Id, "approved", notify: true);

        var data = await ManagementApi.DataAsync(retry);
        Assert.IsTrue(data.GetProperty("statusChange").GetProperty("notified").GetBoolean());
        Assert.AreEqual(2, api.Renter.Sent.Count, "A mail that was accepted is not sent again.");
        Assert.AreEqual(HttpStatusCode.OK, third.StatusCode);
        Assert.AreEqual(2, data.GetProperty("history").GetArrayLength());
    }

    [TestMethod]
    public async Task AnUndoMailsTheRenterAboutTheChange()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        (await api.SetStatusAsync(Id, "approved")).Dispose();

        (await api.SetStatusAsync(Id, "requested", notify: true)).Dispose();

        var mail = api.Renter.Sent.Single();
        Assert.IsTrue(mail.IsUndo);
        Assert.AreEqual(BookingStatus.Requested, mail.Booking.Status);
    }

    [TestMethod]
    public async Task AFirestoreFailureIs503()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        api.Firestore.Fail = HttpStatusCode.InternalServerError;

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual("unavailable", await ManagementApi.ErrorCodeAsync(response));
    }

    [TestMethod]
    public async Task AFailedCommitThatLeavesNoReasonIs503()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id);
        api.Firestore.FailWhen = (_, uri) => uri.AbsolutePath.EndsWith(":commit", StringComparison.Ordinal);

        using var response = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual("requested", api.StoredStatus(Id));
    }

    internal static string EditBody(int guests = 10) => $$"""
        {"name":"Anne de Vries","organisation":"","email":"anne@example.org","phone":"","building":"groot","groupType":"family",
         "date":"2099-06-04","dayparts":["ochtend"],"guests":{{guests}},"remarks":""}
        """;

    private static DateTimeOffset ExpiresAt(ManagementApi api, string id) =>
        DateTimeOffset.Parse(api.Stored(id)["expiresAt"]!["timestampValue"]!.GetValue<string>());
}
