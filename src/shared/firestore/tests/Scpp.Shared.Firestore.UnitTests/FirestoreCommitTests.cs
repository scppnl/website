using System.Net;
using System.Text.Json;

namespace Scpp.Shared.Firestore.UnitTests;

[TestClass]
public sealed class FirestoreCommitTests
{
    private const string Root = "projects/scpp-test-project/databases/(default)/documents";

    private const string Answer = """
        {"writeResults":[{"updateTime":"2026-12-12T12:00:01.5Z"},{"updateTime":"2026-12-12T12:00:01.5Z"},{}],"commitTime":"2026-12-12T12:00:01.5Z"}
        """;

    private static FirestoreWrite[] Writes() =>
    [
        FirestoreWrite.Update("things", "a", new FirestoreUpdate("2026-12-12T11:00:00Z", ["title"], FirestoreContent.Fields(f => f.Text("title", "Bye")))),
        FirestoreWrite.Create("slots", "2027-03-13-middag", FirestoreContent.Fields(f => f.Text("bookingId", "a"))),
        FirestoreWrite.Delete("slots", "2027-03-13-ochtend", "2026-12-11T10:00:00Z"),
    ];

    [TestMethod]
    public async Task ACommitSendsEveryWriteWithItsPreconditionInOneCall()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, Answer));

        var result = await harness.Client.CommitAsync(Writes(), CancellationToken.None);

        var request = harness.Rest.Requests.Single();
        Assert.AreEqual(HttpMethod.Post, request.Method);
        Assert.AreEqual("https://firestore.googleapis.com/v1/projects/scpp-test-project/databases/(default)/documents:commit", request.Uri.AbsoluteUri);
        Assert.AreEqual("Bearer token-1", request.Authorization);
        using var body = JsonDocument.Parse(request.Body!);
        var writes = body.RootElement.GetProperty("writes").EnumerateArray().ToArray();
        Assert.HasCount(3, writes);

        Assert.AreEqual($"{Root}/things/a", writes[0].GetProperty("update").GetProperty("name").GetString());
        Assert.AreEqual("Bye", writes[0].GetProperty("update").GetProperty("fields").GetProperty("title").GetProperty("stringValue").GetString());
        Assert.AreEqual("title", writes[0].GetProperty("updateMask").GetProperty("fieldPaths")[0].GetString());
        Assert.AreEqual("2026-12-12T11:00:00Z", writes[0].GetProperty("currentDocument").GetProperty("updateTime").GetString());

        Assert.AreEqual($"{Root}/slots/2027-03-13-middag", writes[1].GetProperty("update").GetProperty("name").GetString());
        Assert.IsFalse(writes[1].GetProperty("currentDocument").GetProperty("exists").GetBoolean());
        Assert.IsFalse(writes[1].TryGetProperty("updateMask", out _), "a create writes every field");

        Assert.AreEqual($"{Root}/slots/2027-03-13-ochtend", writes[2].GetProperty("delete").GetString());
        Assert.AreEqual("2026-12-11T10:00:00Z", writes[2].GetProperty("currentDocument").GetProperty("updateTime").GetString());

        Assert.AreEqual(FirestoreCommitOutcome.Committed, result.Outcome);
        CollectionAssert.AreEqual(new string?[] { "2026-12-12T12:00:01.5Z", "2026-12-12T12:00:01.5Z", null }, result.UpdateTimes.ToArray());
    }

    [TestMethod]
    [DataRow(HttpStatusCode.BadRequest, """{"error":{"status":"FAILED_PRECONDITION"}}""")]
    [DataRow(HttpStatusCode.Conflict, """{"error":{"status":"ALREADY_EXISTS"}}""")]
    [DataRow(HttpStatusCode.Conflict, """{"error":{"status":"ABORTED"}}""")]
    [DataRow(HttpStatusCode.NotFound, """{"error":{"status":"NOT_FOUND"}}""")]
    public async Task ACommitThatMissesAPreconditionWritesNothing(HttpStatusCode status, string body)
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(status, body));

        var result = await harness.Client.CommitAsync(Writes(), CancellationToken.None);

        Assert.AreEqual(FirestoreCommitOutcome.NotApplied, result.Outcome);
        Assert.IsEmpty(result.UpdateTimes);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.BadRequest, """{"error":{"status":"INVALID_ARGUMENT"}}""")]
    [DataRow(HttpStatusCode.Forbidden, """{"error":{"status":"PERMISSION_DENIED"}}""")]
    [DataRow(HttpStatusCode.InternalServerError, "oops")]
    public async Task AnyOtherFailureIsAProviderErrorWithoutTheBody(HttpStatusCode status, string body)
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(status, body));

        var error = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Client.CommitAsync(Writes(), CancellationToken.None));

        Assert.AreEqual("provider-error", error.Category);
        Assert.DoesNotContain("oops", error.Message);
    }

    [TestMethod]
    [DataRow("""{"commitTime":"2026-12-12T12:00:01Z"}""")]
    [DataRow("""{"writeResults":[{}]}""")]
    [DataRow("""{"writeResults":"x"}""")]
    [DataRow("[]")]
    public async Task AnAnswerWithoutOneResultPerWriteIsUnusable(string body)
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, body));

        var error = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Client.CommitAsync(Writes(), CancellationToken.None));

        Assert.AreEqual("invalid-response", error.Category);
    }
}
