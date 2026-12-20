using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>
/// What an approval does in Bold: one share per lock for the requested period, made only after a manager approves, removed again
/// when the decision goes away, and never a user or an invitation.
/// </summary>
[TestClass]
public sealed class LockAccessTests
{
    private const string Id = AccessRequests.Id;
    private const string DecisionPath = "/access/requests/" + Id + "/decision";
    private const string LockAccessPath = "/access/requests/" + Id + "/lock-access";
    private const string Approve = """{"outcome":"approved","comment":"Akkoord."}""";
    private const string Reject = """{"outcome":"rejected","comment":"Helaas."}""";
    private const string Revise = """{"outcome":"approved","comment":"Toch wel."}""";
    private const string RejectAndMail = """{"outcome":"rejected","comment":"Helaas.","notify":true}""";
    private const string FrontDoor = "voordeur-grote-gebouw";
    private const string WarehouseOuterDoor = "magazijn-buitendeur";

    /// <summary>A summer morning far ahead, so the request is never over: 09:00 to 15:00 in Amsterdam.</summary>
    private static readonly DateTimeOffset Start = new(2030, 7, 10, 7, 0, 0, TimeSpan.Zero);

    private static Task<HttpResponseMessage> DecideAsync(AccessTestHost host, string json, string? manager = null) =>
        host.SendWithTokenAsync(HttpMethod.Put, DecisionPath, manager ?? TestTokens.Karin(), json);

    private static Task<HttpResponseMessage> WithdrawAsync(AccessTestHost host) =>
        host.SendWithTokenAsync(HttpMethod.Delete, DecisionPath, TestTokens.Karin());

    private static Task<HttpResponseMessage> SyncAsync(AccessTestHost host, string? manager = null) =>
        host.SendWithTokenAsync(HttpMethod.Put, LockAccessPath, manager ?? TestTokens.Karin());

    private static async Task<AccessTestHost> HostWithPendingRequestAsync(AccessRequestRecord? request = null)
    {
        var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(request ?? AccessRequests.Pending(start: Start));
        return host;
    }

    private static string[] States(JsonElement data) =>
        [.. data.GetProperty("lockAccess").GetProperty("locks").EnumerateArray()
            .Select(share => $"{share.GetProperty("lock").GetString()}={share.GetProperty("state").GetString()}")];

    private static async Task<string> ErrorCodeAsync(HttpResponseMessage response) => (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString()!;

    private static string[] StoredStates(AccessTestHost host) =>
        [.. host.Cloud.Stored(Id)!.LockAccess!.Locks.Select(share => $"{share.Lock}={share.State}")];

    // ---- approving ----

    [TestMethod]
    public async Task ApprovingMakesOneShareForEachLockForTheRequestedPeriod()
    {
        await using var host = await HostWithPendingRequestAsync();

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = await ApiBody.DataAsync(response);
        CollectionAssert.AreEqual(new[] { $"{FrontDoor}=granted", $"{WarehouseOuterDoor}=granted" }, States(data));
        Assert.HasCount(2, host.Bold.Shares);
        var front = host.Bold.Shares.Single(share => share.DeviceId == 162489).Body!.Value;
        var warehouse = host.Bold.Shares.Single(share => share.DeviceId == 162672).Body!.Value;
        foreach (var body in new[] { front, warehouse }) {
            Assert.AreEqual(142540, body.GetProperty("organizationId").GetInt64());
            Assert.AreEqual(5001, body.GetProperty("receiver").GetProperty("userId").GetInt64());
            // One unbroken window, in the local time of the venue: no schedule, so no daily or weekly repetition.
            Assert.AreEqual("2030-07-10", body.GetProperty("startDate").GetString());
            Assert.AreEqual("09:00:00", body.GetProperty("startTime").GetString());
            Assert.AreEqual("2030-07-10", body.GetProperty("endDate").GetString());
            Assert.AreEqual("15:00:00", body.GetProperty("endTime").GetString());
            Assert.IsFalse(body.TryGetProperty("schedule", out _));
            Assert.IsFalse(body.TryGetProperty("createWebKey", out _));
            // Opening from the app is all they get, and Bold tells the member.
            var permissions = body.GetProperty("permissions");
            foreach (var permission in new[] { "administrate", "remoteActivate", "assignKeyfob", "setPinCode" }) {
                Assert.IsFalse(permissions.GetProperty(permission).GetBoolean(), permission);
            }

            Assert.IsTrue(body.GetProperty("sendNotifications").GetBoolean());
            // Bold removes the share itself a week after it has ended; the API runs no clean-up.
            Assert.AreEqual("WEEK", body.GetProperty("autoRemoveAfter").GetString());
            // Bold requires the receiver's own settings; the member is told about the share by sendNotifications, not by these.
            Assert.IsFalse(body.GetProperty("personalSettings").GetProperty("notifications").GetBoolean());
        }

        Assert.AreEqual(162489, front.GetProperty("source").GetProperty("deviceId").GetInt64());
        Assert.AreEqual($"scpp-access:{Id}:1:{FrontDoor}", front.GetProperty("externalId").GetString());
        Assert.AreEqual($"scpp-access:{Id}:1:{WarehouseOuterDoor}", warehouse.GetProperty("externalId").GetString());
    }

    [TestMethod]
    public async Task TheResponseShowsTheStateOfEachLockAndNothingOfBoldsIds()
    {
        await using var host = await HostWithPendingRequestAsync();

        using var response = await DecideAsync(host, Approve);

        var data = await ApiBody.DataAsync(response);
        var text = data.GetProperty("lockAccess").ToString();
        Assert.IsFalse(text.Contains("5001", StringComparison.Ordinal), "The Bold user id is not for the browser.");
        foreach (var share in host.Bold.Shares) {
            Assert.IsFalse(text.Contains(share.Id.ToString(), StringComparison.Ordinal), "A share id is not for the browser.");
        }

        var stored = host.Cloud.Stored(Id)!.LockAccess!;
        Assert.AreEqual(5001, stored.BoldUserId);
        CollectionAssert.AreEquivalent(host.Bold.Shares.Select(share => share.Id).ToArray(), stored.Locks.Select(share => share.ShareId!.Value).ToArray());
        var fields = host.Cloud.StoredFields(Id)!["lockAccess"]!["mapValue"]!["fields"]!;
        Assert.AreEqual("5001", fields["boldUserId"]!["integerValue"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task OnlyUsersAreLookedUpAndSharesAreMadeListedAndDeleted()
    {
        await using var host = await HostWithPendingRequestAsync();

        using var approved = await DecideAsync(host, Approve);
        using var rejected = await DecideAsync(host, Reject);

        Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
        var allowed = new (string Method, string Path)[] { ("GET", "/v2/users"), ("GET", "/v2/shares"), ("POST", "/v2/shares") };
        foreach (var call in host.Bold.Calls) {
            Assert.IsTrue(allowed.Contains((call.Method, call.Path)) || (call.Method == "DELETE" && call.Path.StartsWith("/v2/shares/", StringComparison.Ordinal)),
                $"{call.Method} {call.Path}");
        }

        Assert.IsEmpty(host.Bold.ForbiddenCalls);
    }

    [TestMethod]
    public async Task NothingGoesToBoldBeforeAManagerApproves()
    {
        await using var host = await HostWithPendingRequestAsync();

        using var list = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests", TestTokens.Karin());
        using var rejected = await DecideAsync(host, Reject);

        Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
        Assert.IsEmpty(host.Bold.Calls);
        Assert.IsNull(host.Cloud.Stored(Id)!.LockAccess);
        Assert.IsFalse((await ApiBody.DataAsync(rejected)).TryGetProperty("lockAccess", out _));
    }

    [TestMethod]
    public async Task ApprovingARequestWhoseTimeHasPassedMakesNoShares()
    {
        await using var host = await HostWithPendingRequestAsync(AccessRequests.Pending(start: AccessRequests.Seconds(DateTimeOffset.UtcNow.AddDays(-2))));

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsEmpty(host.Bold.Shares);
        Assert.DoesNotContain(call => call.Method == "POST", host.Bold.Calls);
        CollectionAssert.AreEqual(new[] { $"{FrontDoor}=removed", $"{WarehouseOuterDoor}=removed" }, States(await ApiBody.DataAsync(response)));
    }

    [TestMethod]
    public async Task ApprovingAgainMakesNoSecondShare()
    {
        await using var host = await HostWithPendingRequestAsync();

        using var first = await DecideAsync(host, Approve);
        using var again = await DecideAsync(host, Approve, TestTokens.ManagerNamed("jan@scpp.nl", "Jan de Vries"));

        Assert.AreEqual(HttpStatusCode.OK, again.StatusCode);
        Assert.HasCount(2, host.Bold.Shares);
        Assert.AreEqual(2, host.Bold.Calls.Count(call => call.Method == "POST"));
        Assert.AreEqual((await ApiBody.DataAsync(first)).GetProperty("revision").GetString(), (await ApiBody.DataAsync(again)).GetProperty("revision").GetString());
    }

    // ---- the requester in Bold ----

    [TestMethod]
    public async Task ARequesterWhoIsNotInBoldCannotBeApprovedAndNothingIsSaved()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.RemoveUsers();

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("bold-user-not-found", await ErrorCodeAsync(response));
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(Id)!.Status);
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.IsEmpty(host.Gmail.Mail);
        Assert.IsEmpty(host.Bold.Shares);
        // Looked up, nothing else: no user and no invitation is ever made.
        Assert.IsTrue(host.Bold.Calls.All(call => call is { Method: "GET", Path: "/v2/users" }));
    }

    [TestMethod]
    public async Task OnlyAnExactMatchOfTheEmailAddressCountsAsTheRequester()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.RemoveUsers();
        // Bold's search is a wildcard: these come back for "mila@scpp.nl", and none of them is Mila.
        host.Bold.AddUser("mila@scpp.nl.example.org", 1);
        host.Bold.AddUser("emila@scpp.nl", 2);
        host.Bold.AddUser(null, 3);

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("bold-user-not-found", await ErrorCodeAsync(response));
    }

    [TestMethod]
    public async Task TheEmailAddressIsMatchedWithoutRegardToCase()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.RemoveUsers();
        host.Bold.AddUser("Mila@SCPP.nl", 5003);
        host.Bold.AddUser("mila@scpp.nl.example.org", 1);

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsTrue(host.Bold.Shares.All(share => share.UserId == 5003));
    }

    [TestMethod]
    public async Task SeveralBoldUsersWithTheAddressAreNotGuessedBetween()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.AddUser("mila@scpp.nl", 5002);

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("bold-user-ambiguous", await ErrorCodeAsync(response));
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(Id)!.Status);
        Assert.IsEmpty(host.Bold.Shares);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.InternalServerError)]
    [DataRow(HttpStatusCode.BadGateway)]
    [DataRow(HttpStatusCode.Unauthorized)]
    [DataRow(HttpStatusCode.Forbidden)]
    public async Task WhenBoldCannotBeAskedWhoTheRequesterIsNothingIsSaved(HttpStatusCode boldAnswer)
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.Down = boldAnswer;

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.AreEqual("bold-unavailable", await ErrorCodeAsync(response));
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(Id)!.Status);
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.IsEmpty(host.Gmail.Mail);
    }

    [TestMethod]
    public async Task RejectingNeedsNoBoldUser()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.RemoveUsers();
        host.Bold.Down = HttpStatusCode.InternalServerError;

        using var response = await DecideAsync(host, Reject);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(AccessRequestStatus.Rejected, host.Cloud.Stored(Id)!.Status);
        Assert.IsEmpty(host.Bold.Calls);
    }

    // ---- when a share cannot be made ----

    [TestMethod]
    public async Task AShareThatCannotBeMadeLeavesTheDecisionSavedAndTheLockMarkedFailed()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreates(HttpStatusCode.InternalServerError);

        using var response = await DecideAsync(host, """{"outcome":"approved","comment":"Akkoord.","notify":true}""");

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.AreEqual("lock-access-failed", await ErrorCodeAsync(response));
        var stored = host.Cloud.Stored(Id)!;
        Assert.AreEqual(AccessRequestStatus.Approved, stored.Status);
        CollectionAssert.AreEqual(new[] { $"FrontDoorLargeBuilding=Failed", "WarehouseOuterDoor=Granted" }, StoredStates(host));
        Assert.HasCount(1, host.Bold.Shares);
        // Nobody is told they can get in while the door does not know them yet.
        Assert.IsEmpty(host.Gmail.Mail);
        // The manager sees it when the request is loaded again.
        using var loaded = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests/" + Id, TestTokens.Karin());
        CollectionAssert.AreEqual(new[] { $"{FrontDoor}=failed", $"{WarehouseOuterDoor}=granted" }, States(await ApiBody.DataAsync(loaded)));
    }

    [TestMethod]
    public async Task ARefusedShareKeepsBoldsStatusAndCodeOnTheLockLine()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreate(HttpStatusCode.BadRequest, """{"code":"InvalidDevice","message":"Device 162489 is not yours"}""");

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        var log = host.LogText();
        StringAssert.Contains(log, "BoldStatus=400");
        StringAssert.Contains(log, "BoldErrorCode=\"InvalidDevice\"");
    }

    [TestMethod]
    public async Task ACodeThatIsNotAPlainIdentifierIsNotKeptOnTheLockLine()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreate(HttpStatusCode.UnprocessableEntity, """{"code":"Not an identifier at all"}""");

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        StringAssert.Contains(host.LogText(), "status 422, code null");
    }

    [TestMethod]
    public async Task AConflictThatIsNotADuplicateIsAFailedLockWithItsCode()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreate(HttpStatusCode.Conflict, """{"code":"ShareOverlaps","message":"x"}""");

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.AreEqual("lock-access-failed", await ErrorCodeAsync(response));
        var log = host.LogText();
        StringAssert.Contains(log, "BoldStatus=409");
        StringAssert.Contains(log, "BoldErrorCode=\"ShareOverlaps\"");
    }

    [TestMethod]
    public async Task TryingAgainMakesTheMissingShareAndNoSecondOne()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreates(HttpStatusCode.InternalServerError);
        using var failed = await DecideAsync(host, Approve);

        using var retried = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.OK, retried.StatusCode);
        CollectionAssert.AreEqual(new[] { $"{FrontDoor}=granted", $"{WarehouseOuterDoor}=granted" }, States(await ApiBody.DataAsync(retried)));
        Assert.HasCount(2, host.Bold.Shares);
        Assert.AreEqual(3, host.Bold.Calls.Count(call => call.Method == "POST"), "Two for the first try (one refused), one for the retry.");
    }

    [TestMethod]
    public async Task RepeatingTheApprovalAfterAFailureMailsTheMemberOnceBoldIsInLine()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreates(HttpStatusCode.InternalServerError);
        const string json = """{"outcome":"approved","comment":"Akkoord.","notify":true}""";
        using var failed = await DecideAsync(host, json);

        using var repeated = await DecideAsync(host, json);

        Assert.AreEqual(HttpStatusCode.OK, repeated.StatusCode);
        Assert.HasCount(2, host.Bold.Shares);
        Assert.HasCount(1, host.Gmail.Mail);
        Assert.IsTrue(host.Cloud.Stored(Id)!.Decision!.Notified);
    }

    [TestMethod]
    public async Task AShareMadeWhoseAnswerWasLostIsTakenOverAndNotMadeTwice()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.LoseCreateAnswers(1);
        using var first = await DecideAsync(host, Approve);

        using var retried = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.BadGateway, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, retried.StatusCode);
        Assert.HasCount(2, host.Bold.Shares);
        CollectionAssert.AreEquivalent(host.Bold.Shares.Select(share => share.Id).ToArray(), host.Cloud.Stored(Id)!.LockAccess!.Locks.Select(share => share.ShareId!.Value).ToArray());
    }

    [TestMethod]
    public async Task WhenBoldDoesNotListExternalIdsNoSecondShareIsMadeEither()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.LoseCreateAnswers(1);
        using var first = await DecideAsync(host, Approve);
        host.Bold.ListsOmitExternalIds = true;

        using var retried = await SyncAsync(host);

        // The share cannot be recognized, but making it again is refused as a duplicate: it stays failed, nothing is doubled or deleted.
        Assert.AreEqual(HttpStatusCode.BadGateway, retried.StatusCode);
        Assert.HasCount(2, host.Bold.Shares);
        Assert.AreEqual("FrontDoorLargeBuilding=Failed", StoredStates(host)[0]);
    }

    [TestMethod]
    public async Task RepeatingAnApprovalWhenBoldDoesNotListExternalIdsKeepsTheRecordedShares()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        var shareIds = host.Bold.Shares.Select(share => share.Id).ToArray();
        host.Bold.ListsOmitExternalIds = true;

        using var repeated = await DecideAsync(host, Approve);

        // The recorded shares are still on the doors, so they are the access: no duplicate conflict, no failed lock, no second share.
        Assert.AreEqual(HttpStatusCode.OK, repeated.StatusCode);
        Assert.AreEqual(2, Count(StoredStates(host), "Granted"));
        CollectionAssert.AreEquivalent(shareIds, host.Bold.Shares.Select(share => share.Id).ToArray());
        Assert.AreEqual(2, host.Bold.Calls.Count(call => call is { Method: "POST", Path: "/v2/shares" }), "only the first approval made shares");
        host.Bold.AssertNothingForbidden();
    }

    [TestMethod]
    public async Task RevisingAnApprovalWhenBoldDoesNotListExternalIdsMakesNoSecondShare()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        var shareIds = host.Bold.Shares.Select(share => share.Id).ToArray();
        host.Bold.ListsOmitExternalIds = true;

        using var revised = await DecideAsync(host, Revise);

        // A revision is a new history entry, so the external id a new share would get differs: the recorded share is used instead.
        Assert.AreEqual(HttpStatusCode.OK, revised.StatusCode);
        Assert.AreEqual("Toch wel.", host.Cloud.Stored(Id)!.Decision!.Comment);
        CollectionAssert.AreEquivalent(shareIds, host.Bold.Shares.Select(share => share.Id).ToArray());
        CollectionAssert.AreEquivalent(shareIds, host.Cloud.Stored(Id)!.LockAccess!.Locks.Select(share => share.ShareId!.Value).ToArray());
        Assert.AreEqual(2, host.Bold.Calls.Count(call => call is { Method: "POST", Path: "/v2/shares" }));
    }

    [TestMethod]
    public async Task ARecordedShareThatIsNoLongerOnTheDoorIsMadeAgain()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        var oldIds = host.Bold.Shares.Select(share => share.Id).ToArray();
        foreach (var id in oldIds) {
            host.Bold.RemoveShare(id);
        }

        host.Bold.ListsOmitExternalIds = true;

        using var retried = await SyncAsync(host);

        // A recorded id is only trusted while the share is still listed: one removed in the Portal is not access any more.
        Assert.AreEqual(HttpStatusCode.OK, retried.StatusCode);
        Assert.HasCount(2, host.Bold.Shares);
        Assert.IsFalse(host.Bold.Shares.Any(share => oldIds.Contains(share.Id)));
        CollectionAssert.AreEquivalent(host.Bold.Shares.Select(share => share.Id).ToArray(),
            host.Cloud.Stored(Id)!.LockAccess!.Locks.Select(share => share.ShareId!.Value).ToArray());
    }

    [TestMethod]
    public async Task AReplacementWhoseAnswerWasLostIsNotCalledRemovedByAWithdrawal()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        foreach (var share in host.Bold.Shares) {
            host.Bold.RemoveShare(share.Id);
        }

        host.Bold.ListsOmitExternalIds = true;
        host.Bold.LoseCreateAnswers(1);
        using var retried = await SyncAsync(host);

        // One replacement was made and heard of, the other was made and its answer lost.
        Assert.AreEqual(HttpStatusCode.BadGateway, retried.StatusCode);
        Assert.AreEqual(1, Count(StoredStates(host), "Failed"));
        Assert.IsNull(host.Cloud.Stored(Id)!.LockAccess!.Locks.Single(share => share.State == AccessLockShareState.Failed).ShareId,
            "the id that is gone does not stand for the share that may exist");
        Assert.HasCount(2, host.Bold.Shares);

        using var withdrawn = await WithdrawAsync(host);

        // Removing the gone id finds nothing, which is no proof about the replacement: the lock stays failed, and no share that
        // cannot be told from somebody else's is deleted.
        Assert.AreEqual(HttpStatusCode.BadGateway, withdrawn.StatusCode);
        Assert.AreEqual("lock-access-failed", await ErrorCodeAsync(withdrawn));
        Assert.AreEqual(1, Count(StoredStates(host), "Failed"));
        Assert.AreEqual(1, Count(StoredStates(host), "Removed"));
        Assert.HasCount(1, host.Bold.Shares);
    }

    [TestMethod]
    public async Task AnApprovalWhenBoldAnswersTheUserListWithANullEntryIsBadGatewayAndSavesNothing()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.ListsHoldNull = true;

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.AreEqual("bold-unavailable", await ErrorCodeAsync(response));
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(Id)!.Status);
        Assert.IsEmpty(host.Bold.Shares);
    }

    [TestMethod]
    public async Task ASharesListWithANullEntryLeavesTheLockFailedInsteadOfCrashing()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        host.Bold.ListsHoldNull = true;

        using var retried = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.BadGateway, retried.StatusCode);
        Assert.AreEqual("lock-access-failed", await ErrorCodeAsync(retried));
        Assert.AreEqual(2, Count(StoredStates(host), "Failed"));
        Assert.HasCount(2, host.Bold.Shares);
    }

    [TestMethod]
    public async Task ARequestThatKeepsChangingWhileItsUserIsClaimedIsReportedAsNotInLineAndGetsNoShares()
    {
        // An approval from before Bold was connected has no user stored: that is stored first, before any share is made.
        await using var host = await HostWithPendingRequestAsync(AccessRequests.Decided(AccessDecisionOutcome.Approved, start: Start));
        host.Cloud.ChangeBehindTheApi(3);

        using var response = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.AreEqual("lock-access-failed", await ErrorCodeAsync(response));
        StringAssert.Contains(host.LogText(), "kept changing");
        Assert.IsEmpty(host.Bold.Shares);
        using var next = await SyncAsync(host);
        Assert.AreEqual(HttpStatusCode.OK, next.StatusCode);
        Assert.HasCount(2, host.Bold.Shares);
    }

    [TestMethod]
    public async Task SharesMadeWhileTheRequestKeepsChangingAreFoundAgainOnTheNextTry()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreates(HttpStatusCode.InternalServerError, HttpStatusCode.InternalServerError);
        using var approved = await DecideAsync(host, Approve);
        Assert.AreEqual(HttpStatusCode.BadGateway, approved.StatusCode);
        Assert.IsEmpty(host.Bold.Shares);
        host.Cloud.ChangeBehindTheApi(3);

        using var response = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        StringAssert.Contains(host.LogText(), "kept changing");
        // The work is not lost: the shares exist, and the next try finds them.
        Assert.HasCount(2, host.Bold.Shares);
        using var next = await SyncAsync(host);
        Assert.AreEqual(HttpStatusCode.OK, next.StatusCode);
        Assert.HasCount(2, host.Bold.Shares);
    }

    // ---- rejecting and withdrawing ----

    [TestMethod]
    public async Task RejectingAnApprovedRequestRemovesItsShares()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        Assert.HasCount(2, host.Bold.Shares);

        using var rejected = await DecideAsync(host, Reject);

        Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
        Assert.IsEmpty(host.Bold.Shares);
        CollectionAssert.AreEqual(new[] { $"{FrontDoor}=removed", $"{WarehouseOuterDoor}=removed" }, States(await ApiBody.DataAsync(rejected)));
        Assert.IsTrue(host.Cloud.Stored(Id)!.LockAccess!.Locks.All(share => share.ShareId is null));
    }

    [TestMethod]
    public async Task WithdrawingTheApprovalRemovesItsShares()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);

        using var withdrawn = await WithdrawAsync(host);

        Assert.AreEqual(HttpStatusCode.OK, withdrawn.StatusCode);
        Assert.IsEmpty(host.Bold.Shares);
        var data = await ApiBody.DataAsync(withdrawn);
        Assert.AreEqual("pending", data.GetProperty("status").GetString());
        CollectionAssert.AreEqual(new[] { $"{FrontDoor}=removed", $"{WarehouseOuterDoor}=removed" }, States(data));
    }

    [TestMethod]
    public async Task ApprovingAgainAfterARejectionMakesNewShares()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        using var rejected = await DecideAsync(host, Reject);

        using var again = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.OK, again.StatusCode);
        Assert.HasCount(2, host.Bold.Shares);
        Assert.IsTrue(host.Bold.Shares.All(share => share.ExternalId!.StartsWith($"scpp-access:{Id}:3:", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task OnlyTheRequestsOwnSharesAreRemoved()
    {
        await using var host = await HostWithPendingRequestAsync();
        // Mila has shares on the same door that someone made in the Portal, and one that belongs to another request.
        var byHand = host.Bold.AddForeignShare(162489, 5001);
        var otherRequest = host.Bold.AddForeignShare(162489, 5001, $"scpp-access:OtherRequestId0000000:1:{FrontDoor}");
        var otherLock = host.Bold.AddForeignShare(162672, 5001, "made-by-another-system");
        using var approved = await DecideAsync(host, Approve);
        Assert.HasCount(5, host.Bold.Shares);

        using var rejected = await DecideAsync(host, Reject);

        Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
        CollectionAssert.AreEquivalent(new[] { byHand.Id, otherRequest.Id, otherLock.Id }, host.Bold.Shares.Select(share => share.Id).ToArray());
    }

    [TestMethod]
    public async Task WhenBoldDoesNotListExternalIdsTheRecordedSharesAreStillRemovedAndNothingElse()
    {
        await using var host = await HostWithPendingRequestAsync();
        var byHand = host.Bold.AddForeignShare(162489, 5001);
        using var approved = await DecideAsync(host, Approve);
        host.Bold.ListsOmitExternalIds = true;

        using var rejected = await DecideAsync(host, Reject);

        Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
        CollectionAssert.AreEqual(new[] { byHand.Id }, host.Bold.Shares.Select(share => share.Id).ToArray());
    }

    [TestMethod]
    public async Task AShareThatCannotBeRemovedIsReportedAndRemovedOnTheNextTry()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        host.Bold.Down = HttpStatusCode.InternalServerError;

        using var rejected = await DecideAsync(host, Reject);

        Assert.AreEqual(HttpStatusCode.BadGateway, rejected.StatusCode);
        Assert.AreEqual("lock-access-failed", await ErrorCodeAsync(rejected));
        Assert.AreEqual(AccessRequestStatus.Rejected, host.Cloud.Stored(Id)!.Status);
        CollectionAssert.AreEqual(new[] { "FrontDoorLargeBuilding=Failed", "WarehouseOuterDoor=Failed" }, StoredStates(host));
        Assert.HasCount(2, host.Bold.Shares);

        host.Bold.Down = null;
        using var retried = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.OK, retried.StatusCode);
        Assert.IsEmpty(host.Bold.Shares);
        CollectionAssert.AreEqual(new[] { $"{FrontDoor}=removed", $"{WarehouseOuterDoor}=removed" }, States(await ApiBody.DataAsync(retried)));
    }

    [TestMethod]
    public async Task ARejectionThatLandsWhileAnApprovalIsBeingSyncedLeavesNoShares()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.BeforeCreateAsync = async () => {
            host.Bold.BeforeCreateAsync = null;
            using var rejected = await DecideAsync(host, Reject, TestTokens.ManagerNamed("jan@scpp.nl", "Jan de Vries"));
            Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
        };

        using var approved = await DecideAsync(host, Approve);

        Assert.AreEqual(AccessRequestStatus.Rejected, host.Cloud.Stored(Id)!.Status);
        Assert.IsEmpty(host.Bold.Shares, "A share made after the rejection must not outlive it.");
        CollectionAssert.AreEqual(new[] { "FrontDoorLargeBuilding=Removed", "WarehouseOuterDoor=Removed" }, StoredStates(host));
    }

    // ---- the review of the first version: revoking, claiming, stale results, and time ----

    private static string Jan => TestTokens.ManagerNamed("jan@scpp.nl", "Jan de Vries");

    private static int Count(string[] states, string state) => states.Count(candidate => candidate.EndsWith("=" + state, StringComparison.Ordinal));

    [TestMethod]
    public async Task ARejectionDoesNotCallAShareRemovedWhenAfterALostAnswerItCannotBeToldFromOthers()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.LoseCreateAnswers(1);
        using var approved = await DecideAsync(host, Approve);
        Assert.AreEqual(HttpStatusCode.BadGateway, approved.StatusCode);
        host.Bold.ListsOmitExternalIds = true;

        using var rejected = await DecideAsync(host, Reject);

        // One lock has a recorded share and is removed; the other has a share whose creation was never confirmed, which cannot be
        // recognized, so it is not deleted blindly and not called removed either.
        Assert.AreEqual(HttpStatusCode.BadGateway, rejected.StatusCode);
        Assert.AreEqual("lock-access-failed", await ErrorCodeAsync(rejected));
        Assert.AreEqual(AccessRequestStatus.Rejected, host.Cloud.Stored(Id)!.Status);
        var states = StoredStates(host);
        Assert.AreEqual(1, Count(states, "Failed"));
        Assert.AreEqual(1, Count(states, "Removed"));
        Assert.HasCount(1, host.Bold.Shares);
        StringAssert.Contains(host.LogText(), "unidentifiable-share");

        // The manager removes it in the Portal, and trying again confirms that nothing is left.
        host.Bold.RemoveShare(host.Bold.Shares[0].Id);
        using var retried = await SyncAsync(host);
        Assert.AreEqual(HttpStatusCode.OK, retried.StatusCode);
        Assert.AreEqual(2, Count(StoredStates(host), "Removed"));
    }

    [TestMethod]
    public async Task ALockWithoutARecordedRowIsNotCalledRemovedWhileAnUnidentifiableShareIsOnItsDoor()
    {
        var request = AccessRequests.Decided(AccessDecisionOutcome.Rejected, start: Start) with
        {
            LockAccess = new AccessRequestLockAccessRecord { BoldUserId = 5001, Locks = [] },
        };
        await using var host = await HostWithPendingRequestAsync(request);
        host.Bold.AddForeignShare(162489, 5001);

        using var response = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        CollectionAssert.AreEqual(new[] { "FrontDoorLargeBuilding=Failed", "WarehouseOuterDoor=Removed" }, StoredStates(host));
        Assert.HasCount(1, host.Bold.Shares, "What cannot be recognized is never deleted.");
    }

    [TestMethod]
    public async Task AConfirmedLockIsRemovedAllTheSameWhenSomeoneElsesShareHasNoExternalId()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        var foreign = host.Bold.AddForeignShare(162489, 5001);

        using var rejected = await DecideAsync(host, Reject);

        Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
        CollectionAssert.AreEqual(new[] { "FrontDoorLargeBuilding=Removed", "WarehouseOuterDoor=Removed" }, StoredStates(host));
        CollectionAssert.AreEqual(new[] { foreign.Id }, host.Bold.Shares.Select(share => share.Id).ToArray());
    }

    [TestMethod]
    public async Task AWithdrawalDuringTheFirstSyncOfAnEarlierApprovalLeavesNoShares()
    {
        await using var host = await HostWithPendingRequestAsync(AccessRequests.Decided(AccessDecisionOutcome.Approved, start: Start));
        host.Bold.BeforeCreateAsync = async () => {
            host.Bold.BeforeCreateAsync = null;
            using var withdrawn = await host.SendWithTokenAsync(HttpMethod.Delete, DecisionPath, Jan);
            Assert.AreEqual(HttpStatusCode.OK, withdrawn.StatusCode);
        };

        using var response = await SyncAsync(host);

        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(Id)!.Status);
        Assert.IsEmpty(host.Bold.Shares, "Shares made before the withdrawal was known must not outlive it.");
        Assert.AreEqual(5001, host.Cloud.Stored(Id)!.LockAccess!.BoldUserId);
        Assert.AreEqual(2, Count(StoredStates(host), "Removed"));
    }

    [TestMethod]
    public async Task ARetryThatReadARejectionDoesNotReportItsOwnSnapshotWhenAnApprovalCameInMeanwhile()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        using var rejected = await DecideAsync(host, Reject);
        Assert.IsEmpty(host.Bold.Shares);
        host.Bold.BeforeListAsync = async () => {
            host.Bold.BeforeListAsync = null;
            using var reapproved = await DecideAsync(host, Revise, Jan);
            Assert.AreEqual(HttpStatusCode.OK, reapproved.StatusCode);
        };

        using var retried = await SyncAsync(host);

        // What the retry saw (a rejection, all locks removed) equals what was recorded, but it is no longer the request.
        Assert.AreEqual(HttpStatusCode.OK, retried.StatusCode);
        Assert.AreEqual(AccessRequestStatus.Approved, host.Cloud.Stored(Id)!.Status);
        Assert.HasCount(2, host.Bold.Shares);
        var stored = host.Cloud.Stored(Id)!.LockAccess!;
        Assert.AreEqual(2, Count(StoredStates(host), "Granted"));
        CollectionAssert.AreEquivalent(host.Bold.Shares.Select(share => share.Id).ToArray(), stored.Locks.Select(share => share.ShareId!.Value).ToArray());
    }

    [TestMethod]
    public async Task ARequesterWhoseAddressNowBelongsToAnotherBoldUserIsRefusedUntilTheOldAccessIsRevoked()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        host.Bold.RemoveUsers();
        host.Bold.AddUser("mila@scpp.nl", 6002);

        using var again = await DecideAsync(host, Revise);

        Assert.AreEqual(HttpStatusCode.Conflict, again.StatusCode);
        Assert.AreEqual("bold-user-changed", await ErrorCodeAsync(again));
        var stored = host.Cloud.Stored(Id)!;
        Assert.AreEqual(5001, stored.LockAccess!.BoldUserId);
        Assert.AreEqual("Akkoord.", stored.Decision!.Comment);
        Assert.HasCount(2, host.Bold.Shares);

        // Rejecting revokes the old user's shares, and then approving binds the new one.
        using var rejected = await DecideAsync(host, Reject);
        Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
        Assert.IsEmpty(host.Bold.Shares);
        using var reapproved = await DecideAsync(host, Approve);
        Assert.AreEqual(HttpStatusCode.OK, reapproved.StatusCode);
        Assert.AreEqual(6002, host.Cloud.Stored(Id)!.LockAccess!.BoldUserId);
        Assert.IsTrue(host.Bold.Shares.All(share => share.UserId == 6002));
        Assert.HasCount(2, host.Bold.Shares);
    }

    [TestMethod]
    public async Task ARequestInTheHourThatOccursTwiceCannotBeApprovedButCanBeRejected()
    {
        var request = AccessRequests.Pending(start: DateTimeOffset.Parse("2027-10-31T00:30:00Z"));
        await using var host = await HostWithPendingRequestAsync(request);

        using var approved = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.Conflict, approved.StatusCode);
        Assert.AreEqual("period-not-supported", await ErrorCodeAsync(approved));
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(Id)!.Status);
        Assert.IsEmpty(host.Bold.Shares);
        using var rejected = await DecideAsync(host, Reject);
        Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
    }

    [TestMethod]
    public async Task ARevisedApprovalForTheSameBoldUserIsNotRefused()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);

        using var revised = await DecideAsync(host, Revise);

        Assert.AreEqual(HttpStatusCode.OK, revised.StatusCode);
        Assert.AreEqual("Toch wel.", host.Cloud.Stored(Id)!.Decision!.Comment);
        Assert.HasCount(2, host.Bold.Shares);
    }

    [TestMethod]
    public async Task ARejectionThatAnotherManagerSupersededIsNotMailedAndIsReportedAsChanged()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        host.Bold.BeforeListAsync = async () => {
            host.Bold.BeforeListAsync = null;
            using var reapproved = await DecideAsync(host, Revise, Jan);
            Assert.AreEqual(HttpStatusCode.OK, reapproved.StatusCode);
        };

        using var rejected = await DecideAsync(host, RejectAndMail);

        // The rejection was saved, then replaced by the approval: no mail about either, and no revision to undo the newer one with.
        Assert.AreEqual(HttpStatusCode.PreconditionFailed, rejected.StatusCode);
        Assert.IsEmpty(host.Gmail.Mail);
        Assert.AreEqual(AccessRequestStatus.Approved, host.Cloud.Stored(Id)!.Status);
        Assert.HasCount(2, host.Bold.Shares);
    }

    [TestMethod]
    public async Task AWithdrawalThatAnotherManagerSupersededIsReportedAsChanged()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        host.Bold.BeforeListAsync = async () => {
            host.Bold.BeforeListAsync = null;
            using var reapproved = await DecideAsync(host, Revise, Jan);
            Assert.AreEqual(HttpStatusCode.OK, reapproved.StatusCode);
        };

        using var withdrawn = await WithdrawAsync(host);

        Assert.AreEqual(HttpStatusCode.PreconditionFailed, withdrawn.StatusCode);
        Assert.AreEqual(AccessRequestStatus.Approved, host.Cloud.Stored(Id)!.Status);
    }

    [TestMethod]
    public async Task ASlowBoldEndsInAnAnswerAndMarksTheLocksFailed()
    {
        await using var host = await AccessTestHost.StartAsync(builder =>
            builder.Services.AddSingleton(new BoldBudgets(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(300))));
        host.Cloud.Seed(AccessRequests.Pending(start: Start));
        host.Bold.ShareLatency = TimeSpan.FromSeconds(30);
        var watch = Stopwatch.StartNew();

        using var response = await DecideAsync(host, Approve);

        Assert.IsLessThan(10_000, watch.ElapsedMilliseconds, "Bold's slowness must not become the request's.");
        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.AreEqual("lock-access-failed", await ErrorCodeAsync(response));
        Assert.AreEqual(AccessRequestStatus.Approved, host.Cloud.Stored(Id)!.Status);
        Assert.AreEqual(2, Count(StoredStates(host), "Failed"));
        StringAssert.Contains(host.LogText(), "timeout");
    }

    [TestMethod]
    public async Task ASlowBoldBeforeTheDecisionIsSavedSavesNothing()
    {
        await using var host = await AccessTestHost.StartAsync(builder =>
            builder.Services.AddSingleton(new BoldBudgets(TimeSpan.FromMilliseconds(300), TimeSpan.FromSeconds(5))));
        host.Cloud.Seed(AccessRequests.Pending(start: Start));
        host.Bold.UserLatency = TimeSpan.FromSeconds(30);
        var watch = Stopwatch.StartNew();

        using var response = await DecideAsync(host, Approve);

        Assert.IsLessThan(10_000, watch.ElapsedMilliseconds);
        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.AreEqual("bold-unavailable", await ErrorCodeAsync(response));
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(Id)!.Status);
    }

    // ---- PUT /access/requests/{id}/lock-access ----

    [TestMethod]
    public async Task AnApprovalFromBeforeBoldWasConnectedGetsItsSharesWhenTheManagerSyncs()
    {
        await using var host = await HostWithPendingRequestAsync(AccessRequests.Decided(AccessDecisionOutcome.Approved, start: Start));

        using var response = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        CollectionAssert.AreEqual(new[] { $"{FrontDoor}=granted", $"{WarehouseOuterDoor}=granted" }, States(await ApiBody.DataAsync(response)));
        Assert.HasCount(2, host.Bold.Shares);
        Assert.AreEqual(AccessDecisionOutcome.Approved, host.Cloud.Stored(Id)!.Decision!.Outcome);
    }

    [TestMethod]
    public async Task SyncingARequestWithoutAccessTouchesNothing()
    {
        await using var host = await HostWithPendingRequestAsync();

        using var response = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsEmpty(host.Bold.Calls);
        Assert.AreEqual(0, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task SyncingNeedsTheRequesterInBold()
    {
        await using var host = await HostWithPendingRequestAsync(AccessRequests.Decided(AccessDecisionOutcome.Approved, start: Start));
        host.Bold.RemoveUsers();

        using var response = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("bold-user-not-found", await ErrorCodeAsync(response));
        Assert.IsTrue(host.Bold.Calls.All(call => call is { Method: "GET", Path: "/v2/users" }));
    }

    [TestMethod]
    public async Task SyncingWhenBoldCannotBeAskedIsBadGateway()
    {
        await using var host = await HostWithPendingRequestAsync(AccessRequests.Decided(AccessDecisionOutcome.Approved, start: Start));
        host.Bold.Down = HttpStatusCode.InternalServerError;

        using var response = await SyncAsync(host);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.AreEqual("bold-unavailable", await ErrorCodeAsync(response));
    }

    [TestMethod]
    public async Task SyncingNeedsTheVersionTheManagerSaw()
    {
        await using var host = await HostWithPendingRequestAsync(AccessRequests.Decided(AccessDecisionOutcome.Approved, start: Start));

        using var without = await host.SendWithTokenAsync(HttpMethod.Put, LockAccessPath, TestTokens.Karin(), ifMatch: AccessTestHost.NoIfMatch);
        using var stale = await host.SendWithTokenAsync(HttpMethod.Put, LockAccessPath, TestTokens.Karin(), ifMatch: "\"an-older-version\"");

        Assert.AreEqual(HttpStatusCode.PreconditionRequired, without.StatusCode);
        Assert.AreEqual(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.IsEmpty(host.Bold.Calls);
    }

    [TestMethod]
    public async Task AManagerCannotSyncTheirOwnRequest()
    {
        await using var host = await HostWithPendingRequestAsync(AccessRequests.Decided(AccessDecisionOutcome.Approved, start: Start) with
        {
            Requester = new("karin@scpp.nl", "Karin Willems"),
        });

        using var response = await SyncAsync(host, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.IsEmpty(host.Bold.Calls);
    }

    [TestMethod]
    public async Task SyncingARequestThatDoesNotExistIsNotFound()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, LockAccessPath, TestTokens.Karin(), ifMatch: "\"x\"");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---- logging ----

    [TestMethod]
    public async Task TheLogNeverHoldsTheKeyOrAHeaderOfBold()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreates(HttpStatusCode.InternalServerError);
        using var failed = await DecideAsync(host, Approve);
        using var retried = await SyncAsync(host);
        host.Bold.Down = HttpStatusCode.Unauthorized;
        using var unauthorized = await DecideAsync(host, Reject);

        var log = host.LogText();
        var basic = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{BoldStub.KeyId}:{BoldStub.Secret}"));
        // Failed calls to Bold log their request and Bold's answer, but never a header, so never the key. Nobody's name is in them either.
        foreach (var secret in new[] { "Mila", "karin@scpp.nl", BoldStub.KeyId, BoldStub.Secret, basic, "Authorization", "Basic " }) {
            Assert.IsFalse(log.Contains(secret, StringComparison.Ordinal), $"The log holds '{secret}'.");
        }

        StringAssert.Contains(log, "could not be brought in line in Bold");
        StringAssert.Contains(log, "provider-error");
        StringAssert.Contains(log, "unauthorized");
        StringAssert.Contains(log, "Bold call was not successful");
        StringAssert.Contains(log, "BoldMethod=\"POST\" BoldUrl=\"https://api.boldsmartlock.com/v2/shares\"");
        StringAssert.Contains(log, "BoldResponseJson=\"private provider body\"");
    }
}
