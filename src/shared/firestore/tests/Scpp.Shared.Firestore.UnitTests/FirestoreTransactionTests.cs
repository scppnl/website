using System.Net;
using System.Text.Json;

namespace Scpp.Shared.Firestore.UnitTests;

[TestClass]
public sealed class FirestoreTransactionTests
{
    private const string Root = "projects/scpp-test-project/databases/(default)/documents";

    private static readonly FirestoreTransaction Open = new("dHJhbnNhY3Rpb24=");

    private static FirestoreWrite[] Writes() =>
        [FirestoreWrite.Create("things", "a", FirestoreContent.Fields(fields => fields.Text("title", "Hello")))];

    [TestMethod]
    public async Task ATransactionIsBegunWithoutOptionsAndKeepsTheIdFirestoreAnswersWith()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, """{"transaction":"dHJhbnNhY3Rpb24="}"""));

        var transaction = await harness.Client.BeginTransactionAsync(CancellationToken.None);

        Assert.AreEqual("dHJhbnNhY3Rpb24=", transaction.Id);
        var request = harness.Rest.Requests.Single();
        Assert.AreEqual(HttpMethod.Post, request.Method);
        Assert.AreEqual("https://firestore.googleapis.com/v1/projects/scpp-test-project/databases/(default)/documents:beginTransaction", request.Uri.AbsoluteUri);
        Assert.AreEqual("{}", request.Body);
        Assert.AreEqual("Bearer token-1", request.Authorization);
    }

    [TestMethod]
    [DataRow("""{}""")]
    [DataRow("""{"transaction":""}""")]
    [DataRow("""{"transaction":5}""")]
    [DataRow("""[]""")]
    public async Task AnAnswerWithoutATransactionIdIsUnusable(string body)
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, body));

        var error = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Client.BeginTransactionAsync(CancellationToken.None));

        Assert.AreEqual("invalid-response", error.Category);
    }

    [TestMethod]
    public async Task ATransactionThatCannotBeBegunIsAProviderError()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.ServiceUnavailable, """{"error":{"status":"UNAVAILABLE"}}"""));

        var error = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Client.BeginTransactionAsync(CancellationToken.None));

        Assert.AreEqual("provider-error", error.Category);
    }

    [TestMethod]
    public async Task AQueryInATransactionNamesItAtTheRootOfTheBody()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, """[{"readTime":"2026-12-12T12:00:02Z"}]"""));

        var documents = await harness.Client.QueryAsync(FirestoreQuery.All("things"), Open, CancellationToken.None);

        Assert.IsEmpty(documents);
        Assert.AreEqual(
            """{"structuredQuery":{"from":[{"collectionId":"things"}]},"transaction":"dHJhbnNhY3Rpb24="}""",
            harness.Rest.Requests.Single().Body);
    }

    [TestMethod]
    public async Task ACommitInATransactionNamesIt()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK,
            """{"writeResults":[{"updateTime":"2026-12-12T12:00:01.5Z"}],"commitTime":"2026-12-12T12:00:01.5Z"}"""));

        var result = await harness.Client.CommitAsync(Writes(), Open, CancellationToken.None);

        Assert.AreEqual(FirestoreCommitOutcome.Committed, result.Outcome);
        using var body = JsonDocument.Parse(harness.Rest.Requests.Single().Body!);
        Assert.AreEqual("dHJhbnNhY3Rpb24=", body.RootElement.GetProperty("transaction").GetString());
        Assert.AreEqual($"{Root}/things/a", body.RootElement.GetProperty("writes")[0].GetProperty("update").GetProperty("name").GetString());
    }

    [TestMethod]
    public async Task ACommitWithoutATransactionNamesNone()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK,
            """{"writeResults":[{"updateTime":"2026-12-12T12:00:01.5Z"}],"commitTime":"2026-12-12T12:00:01.5Z"}"""));

        await harness.Client.CommitAsync(Writes(), CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Rest.Requests.Single().Body!);
        Assert.IsFalse(body.RootElement.TryGetProperty("transaction", out _));
    }

    [TestMethod]
    public async Task ACommitThatFirestoreAbortedIsNotApplied()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.Conflict, """{"error":{"status":"ABORTED"}}"""));

        var result = await harness.Client.CommitAsync(Writes(), Open, CancellationToken.None);

        Assert.AreEqual(FirestoreCommitOutcome.NotApplied, result.Outcome);
    }

    [TestMethod]
    public async Task ARollbackNamesTheTransaction()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, "{}"));

        await harness.Client.RollbackAsync(Open, CancellationToken.None);

        var request = harness.Rest.Requests.Single();
        Assert.AreEqual(HttpMethod.Post, request.Method);
        Assert.AreEqual("https://firestore.googleapis.com/v1/projects/scpp-test-project/databases/(default)/documents:rollback", request.Uri.AbsoluteUri);
        Assert.AreEqual("""{"transaction":"dHJhbnNhY3Rpb24="}""", request.Body);
    }

    [TestMethod]
    public async Task ARollbackThatFailsIsAProviderError()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.BadRequest, """{"error":{"status":"INVALID_ARGUMENT"}}"""));

        var error = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Client.RollbackAsync(Open, CancellationToken.None));

        Assert.AreEqual("provider-error", error.Category);
    }

    [TestMethod]
    public async Task AnIdRangeSelectsOnTheDocumentNameAloneWhateverFieldsTheDocumentsHave()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, """[{"readTime":"2026-12-12T12:00:02Z"}]"""));

        await harness.Client.QueryAsync(FirestoreQuery.IdRange(harness.Settings, "things", "2027-03-11", "2027-03-16"), CancellationToken.None);

        Assert.AreEqual(
            """{"structuredQuery":{"from":[{"collectionId":"things"}],"where":{"compositeFilter":{"op":"AND","filters":[""" +
            """{"fieldFilter":{"field":{"fieldPath":"__name__"},"op":"GREATER_THAN_OR_EQUAL","value":{"referenceValue":"projects/scpp-test-project/databases/(default)/documents/things/2027-03-11"}}},""" +
            """{"fieldFilter":{"field":{"fieldPath":"__name__"},"op":"LESS_THAN","value":{"referenceValue":"projects/scpp-test-project/databases/(default)/documents/things/2027-03-16"}}}]}}}}""",
            harness.Rest.Requests.Single().Body);
    }
}
