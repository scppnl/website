using System.Net;
using System.Text.Json;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary><c>PUT /access-requests/{id}/decision</c>: a manager approves or rejects a request.</summary>
[TestClass]
public sealed class DecideAccessRequestTests
{
    private const string Path = "/access-requests/" + AccessRequests.Id + "/decision";

    [TestMethod]
    public async Task ApprovingStoresTheDecisionAndTheHistory()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(),
            """{"outcome":"approved","comment":"  Akkoord. Wil je na afloop de verwarming terugzetten?  ","notify":true}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var body = await ApiBody.DataAsync(response);
        var root = body;
        Assert.AreEqual("approved", root.GetProperty("status").GetString());
        var decision = root.GetProperty("decision");
        Assert.AreEqual("approved", decision.GetProperty("outcome").GetString());
        Assert.AreEqual("karin@scpp.nl", decision.GetProperty("by").GetProperty("email").GetString());
        Assert.AreEqual("Karin Willems", decision.GetProperty("by").GetProperty("name").GetString());
        Assert.AreEqual("Akkoord. Wil je na afloop de verwarming terugzetten?", decision.GetProperty("comment").GetString());
        var decidedAt = DateTimeOffset.Parse(decision.GetProperty("at").GetString()!);
        Assert.IsTrue(decidedAt >= before && decidedAt <= DateTimeOffset.UtcNow.AddSeconds(1));
        var history = root.GetProperty("history").EnumerateArray().ToArray();
        CollectionAssert.AreEqual(new[] { "submitted", "approved" }, history.Select(entry => entry.GetProperty("event").GetString()).ToArray());
        Assert.AreEqual(decision.GetProperty("at").GetString(), history[1].GetProperty("at").GetString());
        Assert.IsFalse(history[1].GetProperty("revised").GetBoolean());
        Assert.AreEqual("karin@scpp.nl", history[1].GetProperty("by").GetProperty("email").GetString());

        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.AreEqual(AccessRequestStatus.Approved, stored.Status);
        Assert.AreEqual(decidedAt, stored.Decision!.At);
        Assert.AreEqual(2, stored.History.Count);
    }

    [TestMethod]
    public async Task NobodyIsEmailedYetSoTheDecisionSaysSoWhateverWasAsked()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved","notify":true}""");

        var body = await ApiBody.DataAsync(response);
        Assert.IsFalse(body.GetProperty("decision").GetProperty("notified").GetBoolean());
        Assert.IsFalse(body.GetProperty("history").EnumerateArray().Last().GetProperty("notified").GetBoolean());
        Assert.IsFalse(host.Cloud.Stored(AccessRequests.Id)!.Decision!.Notified);
    }

    [TestMethod]
    public async Task RejectingWithoutACommentStoresAnEmptyComment()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"rejected"}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.AreEqual(AccessRequestStatus.Rejected, stored.Status);
        Assert.AreEqual("", stored.Decision!.Comment);
        Assert.AreEqual(AccessDecisionOutcome.Rejected, stored.Decision.Outcome);
    }

    [TestMethod]
    public async Task ChangingADecisionIsARevisionAndTheOldEntryStays()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved));

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.ManagerNamed("jan@scpp.nl", "Jan de Vries"),
            """{"outcome":"rejected","comment":"Toch niet."}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.AreEqual(AccessRequestStatus.Rejected, stored.Status);
        Assert.AreEqual("jan@scpp.nl", stored.Decision!.By.Email);
        CollectionAssert.AreEqual(
            new[] { AccessHistoryEvent.Submitted, AccessHistoryEvent.Approved, AccessHistoryEvent.Rejected },
            stored.History.Select(entry => entry.Event).ToArray());
        Assert.AreEqual(3, stored.History.Count);
        Assert.IsFalse(stored.History[1].Revised);
        Assert.IsTrue(stored.History[2].Revised);
        Assert.AreEqual("karin@scpp.nl", stored.History[1].By!.Email);
        Assert.AreEqual("jan@scpp.nl", stored.History[2].By!.Email);
    }

    [TestMethod]
    public async Task TheSameDecisionAgainChangesNothingAndWritesNothing()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        const string json = """{"outcome":"approved","comment":"Akkoord."}""";

        using var first = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), json);
        using var second = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.ManagerNamed("jan@scpp.nl", "Jan de Vries"), json);

        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, second.StatusCode);
        Assert.AreEqual((await ApiBody.DataAsync(first)).ToString(), (await ApiBody.DataAsync(second)).ToString());
        Assert.AreEqual(1, host.Cloud.Writes);
        Assert.AreEqual(2, host.Cloud.Stored(AccessRequests.Id)!.History.Count);
        Assert.AreEqual("karin@scpp.nl", host.Cloud.Stored(AccessRequests.Id)!.Decision!.By.Email);
    }

    [TestMethod]
    public async Task ANewCommentOnTheSameOutcomeIsARevision()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved, "Akkoord."));

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved","comment":"Akkoord, tot 22:00."}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.AreEqual("Akkoord, tot 22:00.", stored.Decision!.Comment);
        Assert.IsTrue(stored.History.Last().Revised);
        Assert.AreEqual(1, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task WhoDecidesComesFromTheTokenNeverTheBody()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        const string json = """{"outcome":"approved","by":{"email":"voorzitter@scpp.nl","name":"Voorzitter"},"at":"2020-01-01T00:00:00Z","status":"rejected","notified":true}""";

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.ManagerNamed("Karin@SCPP.nl", "Karin Willems"), json);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.AreEqual("karin@scpp.nl", stored.Decision!.By.Email);
        Assert.AreEqual(AccessRequestStatus.Approved, stored.Status);
        Assert.IsGreaterThan(2020, stored.Decision.At.Year);
        Assert.DoesNotContain("voorzitter", host.Cloud.FirestoreCalls.Last().Body);
    }

    [TestMethod]
    public async Task ThePersonWithoutANameIsStoredWithANullName()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        var token = TestTokens.Create(new TokenSpec { Email = "karin@scpp.nl", Permissions = [AccessTestHost.ManagePermission] });

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, token, """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsNull(host.Cloud.Stored(AccessRequests.Id)!.Decision!.By.Name);
    }

    [TestMethod]
    public async Task OnlyTheDecisionFieldsAreWrittenAndOnlyIfNobodyChangedTheRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved","comment":"Akkoord."}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var calls = host.Cloud.FirestoreCalls.ToArray();
        CollectionAssert.AreEqual(new[] { "GET", "PATCH" }, calls.Select(call => call.Method).ToArray());
        var patch = calls[1];
        foreach (var field in new[] { "status", "decision", "history" }) {
            StringAssert.Contains(patch.Query, $"updateMask.fieldPaths={field}");
        }

        StringAssert.Contains(patch.Query, "currentDocument.updateTime=");
        using var body = JsonDocument.Parse(patch.Body);
        CollectionAssert.AreEquivalent(new[] { "status", "decision", "history" }, body.RootElement.GetProperty("fields").EnumerateObject().Select(field => field.Name).ToArray());
        Assert.AreEqual("Bearer service-account-token", patch.Authorization);
    }

    [TestMethod]
    public async Task TheStoredDocumentFollowsTheSchema()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved","comment":"Akkoord."}""");

        var fields = JsonDocument.Parse(host.Cloud.StoredFields(AccessRequests.Id)!.ToJsonString()).RootElement;
        Assert.AreEqual("approved", fields.GetProperty("status").GetProperty("stringValue").GetString());
        var decision = fields.GetProperty("decision").GetProperty("mapValue").GetProperty("fields");
        Assert.AreEqual("approved", decision.GetProperty("outcome").GetProperty("stringValue").GetString());
        var by = decision.GetProperty("by").GetProperty("mapValue").GetProperty("fields");
        Assert.AreEqual("karin@scpp.nl", by.GetProperty("email").GetProperty("stringValue").GetString());
        Assert.AreEqual("Karin Willems", by.GetProperty("name").GetProperty("stringValue").GetString());
        Assert.EndsWith("Z", decision.GetProperty("at").GetProperty("timestampValue").GetString()!);
        Assert.AreEqual("Akkoord.", decision.GetProperty("comment").GetProperty("stringValue").GetString());
        Assert.IsFalse(decision.GetProperty("notified").GetProperty("booleanValue").GetBoolean());
        var entry = fields.GetProperty("history").GetProperty("arrayValue").GetProperty("values")[1].GetProperty("mapValue").GetProperty("fields");
        Assert.AreEqual("approved", entry.GetProperty("event").GetProperty("stringValue").GetString());
        Assert.IsFalse(entry.GetProperty("revised").GetProperty("booleanValue").GetBoolean());
        Assert.IsFalse(entry.GetProperty("notified").GetProperty("booleanValue").GetBoolean());
        Assert.AreEqual("karin@scpp.nl", entry.GetProperty("by").GetProperty("mapValue").GetProperty("fields").GetProperty("email").GetProperty("stringValue").GetString());
        Assert.IsTrue(fields.TryGetProperty("expiresAt", out _), "the retention date stays");
    }

    [TestMethod]
    public async Task AManagerCannotDecideOnTheirOwnRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(requester: "karin@scpp.nl"));

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.ManagerNamed("Karin@SCPP.nl", "Karin Willems"), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.IsFalse(host.Cloud.FirestoreCalls.Any(call => call.Method == "PATCH"));
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(AccessRequests.Id)!.Status);
    }

    [TestMethod]
    public async Task AnotherManagerMayDecideOnThatRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(requester: "karin@scpp.nl"));

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.ManagerNamed("jan@scpp.nl", "Jan de Vries"), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task ACommentOfTheLimitIsAcceptedAndOneMoreIsABadRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var tooLong = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), $$"""{"outcome":"approved","comment":"{{new string('x', 1001)}}"}""");
        var callsAfterRefusal = host.Cloud.FirestoreCalls.Count;
        using var exactly = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), $$"""{"outcome":"approved","comment":" {{new string('x', 1000)}} "}""");

        Assert.AreEqual(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.IsTrue((await ApiBody.FieldsAsync(tooLong)).TryGetProperty("comment", out _));
        Assert.AreEqual(0, callsAfterRefusal);
        Assert.AreEqual(HttpStatusCode.OK, exactly.StatusCode);
    }

    [TestMethod]
    public async Task AnUnknownRequestIsNotFound()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
    }

    [TestMethod]
    [DataRow("abc123")]
    [DataRow("BBVjr4TU7Jtyj5c47tW%2F..")]
    public async Task AnIdThatCouldNeverExistIsNotFoundWithoutAskingFirestore(string id)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, $"/access-requests/{id}/decision", TestTokens.Karin(), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.IsEmpty(host.Cloud.FirestoreCalls);
    }

    [TestMethod]
    public async Task ARequestWhoseRetentionHasEndedCannotBeDecided()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending() with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1) });

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task AnAnswerCarriesTheNewRevisionAndOnlyThatOneIsAcceptedNext()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        var seen = host.Cloud.Revision(AccessRequests.Id);

        using var approved = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""");
        var returned = (await ApiBody.DataAsync(approved)).GetProperty("revision").GetString();
        using var withTheOldOne = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"rejected","comment":"Toch niet."}""",
            ifMatch: AccessTestHost.Quoted(seen!));
        using var withTheReturnedOne = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"rejected","comment":"Toch niet."}""",
            ifMatch: AccessTestHost.Quoted(returned!));

        Assert.AreNotEqual(seen, returned);
        Assert.AreEqual(host.Cloud.Revision(AccessRequests.Id), (await ApiBody.DataAsync(withTheReturnedOne)).GetProperty("revision").GetString());
        Assert.AreEqual(HttpStatusCode.PreconditionFailed, withTheOldOne.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, withTheReturnedOne.StatusCode);
    }

    [TestMethod]
    public async Task ADecisionBasedOnAnOlderVersionIsRefusedAndNothingIsWritten()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        var bothSaw = AccessTestHost.Quoted(host.Cloud.Revision(AccessRequests.Id)!);

        using var rejected = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"rejected","comment":"Geen ruimte."}""", ifMatch: bothSaw);
        using var approved = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.ManagerNamed("jan@scpp.nl", "Jan de Vries"), """{"outcome":"approved"}""", ifMatch: bothSaw);

        Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
        Assert.AreEqual(HttpStatusCode.PreconditionFailed, approved.StatusCode);
        Assert.AreEqual("precondition-failed", (await ApiBody.ErrorAsync(approved)).GetProperty("code").GetString());
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.AreEqual(AccessRequestStatus.Rejected, stored.Status, "the colleague's decision stays");
        Assert.AreEqual("karin@scpp.nl", stored.Decision!.By.Email);
        Assert.AreEqual(1, host.Cloud.Writes);
        Assert.AreEqual(1, host.Cloud.FirestoreCalls.Count(call => call.Method == "PATCH"), "the refused change never reached Firestore");
    }

    [TestMethod]
    public async Task AChangeBetweenReadingAndWritingIsRefusedByFirestoreAndNotTriedAgain()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Cloud.ChangeBehindTheApi(1);

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.AreEqual("precondition-failed", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        CollectionAssert.AreEqual(new[] { "GET", "PATCH" }, host.Cloud.FirestoreCalls.Select(call => call.Method).ToArray());
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(AccessRequests.Id)!.Status);
    }

    [TestMethod]
    public async Task WithoutAnIfMatchHeaderTheDecisionIsNotAcceptedAndFirestoreIsNotAsked()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""", ifMatch: AccessTestHost.NoIfMatch);

        Assert.AreEqual((HttpStatusCode)428, response.StatusCode);
        Assert.AreEqual("precondition-required", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.IsEmpty(host.Cloud.FirestoreCalls);
        Assert.AreEqual(0, host.Cloud.Writes);
    }

    [TestMethod]
    [DataRow("*")]
    [DataRow("2026-12-01T00:00:00.000001Z")]
    [DataRow("W/\"2026-12-01T00:00:00.000001Z\"")]
    [DataRow("\"a\", \"b\"")]
    [DataRow("\"\"")]
    public async Task AnIfMatchThatIsNotOneStrongVersionIsNotAccepted(string ifMatch)
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""", ifMatch: ifMatch);

        Assert.AreEqual((HttpStatusCode)428, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task ARepeatedDecisionNamingTheCurrentVersionChangesNothingAndKeepsTheRevision()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved, "Akkoord."));
        var current = host.Cloud.Revision(AccessRequests.Id);

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved","comment":"Akkoord."}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(current, (await ApiBody.DataAsync(response)).GetProperty("revision").GetString());
        Assert.AreEqual(0, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task ARequestThatIsDeletedWhileDecidingIsNotFound()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Cloud.DeleteBehindTheApi();

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task AnAnswerThatIsNoRequestIsServiceUnavailableNotNotFound()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreAnswers(HttpStatusCode.OK);

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [TestMethod]
    public async Task FirestoreThatCannotBeReachedIsServiceUnavailableAndNothingIsWritten()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Cloud.FirestoreFailure = new HttpRequestException("connection refused");

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task AFailedWriteIsServiceUnavailable()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Cloud.FailNextUpdate(HttpStatusCode.InternalServerError);

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(AccessRequests.Id)!.Status);
    }

    [TestMethod]
    public async Task NothingPersonalIsLoggedWhenDeciding()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, Path, TestTokens.Karin(), """{"outcome":"approved","comment":"Geheime toelichting"}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var logged = host.LogText();
        StringAssert.Contains(logged, AccessRequests.Id);
        foreach (var secret in new[] { "karin@scpp.nl", "Karin Willems", "mila@scpp.nl", "Mila Koster", "Winterkamp", "Geheime toelichting", "service-account-token" }) {
            Assert.DoesNotContain(secret, logged);
        }
    }
}
