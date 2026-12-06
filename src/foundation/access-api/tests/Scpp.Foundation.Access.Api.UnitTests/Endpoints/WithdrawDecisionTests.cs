using System.Net;
using System.Text.Json;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary><c>DELETE /access-requests/{id}/decision</c>: a manager takes a decision back, so the request is pending again.</summary>
[TestClass]
public sealed class WithdrawDecisionTests
{
    private const string Path = "/access-requests/" + AccessRequests.Id + "/decision";

    [TestMethod]
    public async Task WithdrawingMakesTheRequestPendingAgainAndRemovesTheDecision()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved));

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.ManagerNamed("jan@scpp.nl", "Jan de Vries"));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var envelope = await ApiBody.EnvelopeAsync(response);
        Assert.AreEqual(JsonValueKind.Null, envelope.GetProperty("error").ValueKind);
        var data = envelope.GetProperty("data");
        Assert.AreEqual("pending", data.GetProperty("status").GetString(), "the answer is the request as it is now, so nothing has to be read again");
        Assert.IsFalse(data.TryGetProperty("decision", out _));
        Assert.AreEqual("withdrawn", data.GetProperty("history").EnumerateArray().Last().GetProperty("event").GetString());
        Assert.AreEqual(host.Cloud.Revision(AccessRequests.Id), data.GetProperty("revision").GetString());
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.AreEqual(AccessRequestStatus.Pending, stored.Status);
        Assert.IsNull(stored.Decision);
        Assert.IsFalse(host.Cloud.StoredFields(AccessRequests.Id)!.ContainsKey("decision"), "the field is removed, not left behind");
        Assert.AreEqual(3, stored.History.Count);
        var entry = stored.History.Last();
        Assert.AreEqual(AccessHistoryEvent.Withdrawn, entry.Event);
        Assert.AreEqual("jan@scpp.nl", entry.By!.Email);
        Assert.IsFalse(entry.Revised);
        Assert.IsNull(entry.Notified);
        Assert.AreEqual(AccessHistoryEvent.Approved, stored.History[1].Event, "the history keeps what happened");
    }

    [TestMethod]
    public async Task AWithdrawnRequestReadsAsPendingWithoutADecision()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Rejected));
        await (await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin())).Content.ReadAsStringAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests/" + AccessRequests.Id, TestTokens.Karin());

        var body = await ApiBody.DataAsync(response);
        Assert.AreEqual("pending", body.GetProperty("status").GetString());
        Assert.IsFalse(body.TryGetProperty("decision", out _));
        Assert.AreEqual("withdrawn", body.GetProperty("history").EnumerateArray().Last().GetProperty("event").GetString());
    }

    [TestMethod]
    public async Task DecidingAgainAfterAWithdrawalIsNotARevision()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved));
        using var withdrawn = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin());

        using var decided = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"rejected"}""");

        Assert.AreEqual(HttpStatusCode.OK, decided.StatusCode);
        var history = host.Cloud.Stored(AccessRequests.Id)!.History;
        CollectionAssert.AreEqual(
            new[] { AccessHistoryEvent.Submitted, AccessHistoryEvent.Approved, AccessHistoryEvent.Withdrawn, AccessHistoryEvent.Rejected },
            history.Select(entry => entry.Event).ToArray());
        Assert.IsFalse(history.Last().Revised);
    }

    [TestMethod]
    public async Task OnlyTheDecisionFieldsAreWrittenAndTheDecisionIsInTheMask()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved));

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin());

        var patch = host.Cloud.FirestoreCalls.Single(call => call.Method == "PATCH");
        StringAssert.Contains(patch.Query, "updateMask.fieldPaths=decision");
        StringAssert.Contains(patch.Query, "currentDocument.updateTime=");
        using var body = JsonDocument.Parse(patch.Body);
        CollectionAssert.AreEquivalent(new[] { "status", "history" }, body.RootElement.GetProperty("fields").EnumerateObject().Select(field => field.Name).ToArray());
    }

    [TestMethod]
    public async Task APendingRequestHasNoDecisionToWithdraw()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task AnUnknownRequestIsNotFound()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    [TestMethod]
    public async Task AnIdThatCouldNeverExistIsNotFoundWithoutAskingFirestore()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, "/access-requests/abc123/decision", TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.IsEmpty(host.Cloud.FirestoreCalls);
    }

    [TestMethod]
    public async Task AManagerCannotWithdrawTheDecisionOnTheirOwnRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved) with { Requester = new("karin@scpp.nl", "Karin Willems") });

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.ManagerNamed("KARIN@scpp.nl", "Karin Willems"));

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.AreEqual("forbidden", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.AreEqual(AccessRequestStatus.Approved, host.Cloud.Stored(AccessRequests.Id)!.Status);
    }

    [TestMethod]
    public async Task AnUndoBasedOnAnOlderVersionCannotWithdrawALaterDecision()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        using var approved = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""");
        var revisionAfterTheApproval = (await ApiBody.DataAsync(approved)).GetProperty("revision").GetString()!;
        using var revised = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.ManagerNamed("jan@scpp.nl", "Jan de Vries"), """{"outcome":"rejected","comment":"Toch niet."}""");

        using var undo = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin(), ifMatch: AccessTestHost.Quoted(revisionAfterTheApproval));

        Assert.AreEqual(HttpStatusCode.OK, revised.StatusCode);
        Assert.AreEqual(HttpStatusCode.PreconditionFailed, undo.StatusCode);
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.AreEqual(AccessRequestStatus.Rejected, stored.Status, "the colleague's decision stays in force");
        Assert.AreEqual("jan@scpp.nl", stored.Decision!.By.Email);
    }

    [TestMethod]
    public async Task AnUndoWithTheRevisionOfTheDecisionItWithdrawsIsApplied()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        using var approved = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""");
        var revision = (await ApiBody.DataAsync(approved)).GetProperty("revision").GetString()!;

        using var undo = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin(), ifMatch: AccessTestHost.Quoted(revision));

        Assert.AreEqual(HttpStatusCode.OK, undo.StatusCode);
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(AccessRequests.Id)!.Status);
    }

    [TestMethod]
    public async Task WithoutAnIfMatchHeaderNothingIsWithdrawnAndFirestoreIsNotAsked()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved));

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin(), ifMatch: AccessTestHost.NoIfMatch);

        Assert.AreEqual((HttpStatusCode)428, response.StatusCode);
        Assert.AreEqual("precondition-required", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.IsEmpty(host.Cloud.FirestoreCalls);
        Assert.AreEqual(AccessRequestStatus.Approved, host.Cloud.Stored(AccessRequests.Id)!.Status);
    }

    [TestMethod]
    public async Task AChangeBetweenReadingAndWritingIsRefusedByFirestoreAndNotTriedAgain()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved));
        host.Cloud.ChangeBehindTheApi(1);

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.AreEqual("precondition-failed", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.AreEqual(1, host.Cloud.FirestoreCalls.Count(call => call.Method == "PATCH"));
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.AreEqual(AccessRequestStatus.Approved, host.Cloud.Stored(AccessRequests.Id)!.Status);
    }

    [TestMethod]
    public async Task FirestoreThatCannotBeReachedIsServiceUnavailable()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreFailure = new HttpRequestException("connection refused");

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
