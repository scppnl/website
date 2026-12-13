using System.Net;
using Scpp.Shared.Api.Hosting.Google;

namespace Scpp.Shared.Firestore.UnitTests;

[TestClass]
public sealed class FirestoreClientTests
{
    private const string Document = """
        {"name":"projects/scpp-test-project/databases/(default)/documents/things/abc","fields":{"title":{"stringValue":"Hello"}},
         "createTime":"2026-12-12T12:00:00Z","updateTime":"2026-12-12T12:00:01.123456Z"}
        """;

    private static HttpContent Body() => FirestoreContent.Fields(fields => fields.Text("title", "Hello"));

    [TestMethod]
    public async Task AGetReadsTheDocumentAsTheServiceAccountAndKeepsItsVersion()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, Document));

        var document = await harness.Client.GetAsync("things", "abc", CancellationToken.None);

        Assert.IsNotNull(document);
        Assert.AreEqual("abc", document.Id);
        Assert.AreEqual("2026-12-12T12:00:01.123456Z", document.UpdateTime);
        Assert.AreEqual("Hello", FirestoreFieldReader.Text(document.Fields, "title"));
        var request = harness.Rest.Requests.Single();
        Assert.AreEqual(HttpMethod.Get, request.Method);
        Assert.AreEqual("https://firestore.googleapis.com/v1/projects/scpp-test-project/databases/(default)/documents/things/abc", request.Uri.GetLeftPart(UriPartial.Path));
        Assert.AreEqual("Bearer token-1", request.Authorization);
    }

    [TestMethod]
    public async Task AMissingDocumentIsNull()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.NotFound, """{"error":{"status":"NOT_FOUND"}}"""));

        Assert.IsNull(await harness.Client.GetAsync("things", "abc", CancellationToken.None));
    }

    [TestMethod]
    public async Task TheTokenIsFetchedOnceAndAgainAfterItExpires()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, Document));

        await harness.Client.GetAsync("things", "abc", CancellationToken.None);
        harness.Clock.Advance(TimeSpan.FromMinutes(30));
        await harness.Client.GetAsync("things", "abc", CancellationToken.None);
        Assert.HasCount(1, harness.Metadata.Requests);

        harness.Clock.Advance(TimeSpan.FromMinutes(30));
        await harness.Client.GetAsync("things", "abc", CancellationToken.None);
        Assert.HasCount(2, harness.Metadata.Requests);
        StringAssert.Contains(harness.Metadata.Requests[0].Uri.Query, Uri.EscapeDataString(FirestoreClient.DatastoreScope));
    }

    [TestMethod]
    public async Task TheEmulatorGetsTheFixedOwnerTokenAndNeverTheMetadataServer()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, Document), emulator: "localhost:8080");

        await harness.Client.GetAsync("things", "abc", CancellationToken.None);

        Assert.AreEqual("Bearer owner", harness.Rest.Requests.Single().Authorization);
        Assert.AreEqual("http://localhost:8080/v1/projects/scpp-test-project/databases/(default)/documents/things/abc", harness.Rest.Requests.Single().Uri.AbsoluteUri);
        Assert.IsEmpty(harness.Metadata.Requests);
    }

    [TestMethod]
    public async Task ACreateNeverOverwritesAndReturnsTheNewVersion()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, Document));

        var result = await harness.Client.CreateAsync("things", "abc", Body(), CancellationToken.None);

        Assert.AreEqual(FirestoreWriteOutcome.Written, result.Outcome);
        Assert.AreEqual("2026-12-12T12:00:01.123456Z", result.UpdateTime);
        var request = harness.Rest.Requests.Single();
        Assert.AreEqual(HttpMethod.Patch, request.Method);
        Assert.AreEqual("currentDocument.exists=false", request.Uri.Query.TrimStart('?'));
        Assert.AreEqual("""{"fields":{"title":{"stringValue":"Hello"}}}""", request.Body);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.Conflict, """{"error":{"status":"ALREADY_EXISTS"}}""")]
    [DataRow(HttpStatusCode.BadRequest, """{"error":{"status":"FAILED_PRECONDITION"}}""")]
    public async Task ACreateOfATakenIdIsAlreadyExists(HttpStatusCode status, string body)
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(status, body));

        var result = await harness.Client.CreateAsync("things", "abc", Body(), CancellationToken.None);

        Assert.AreEqual(FirestoreWriteOutcome.AlreadyExists, result.Outcome);
        Assert.IsNull(result.UpdateTime);
    }

    [TestMethod]
    public async Task AnUpdateNamesTheFieldsItWritesAndTheVersionItRead()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, Document));
        var update = new FirestoreUpdate("2026-12-12T12:00:00.5Z", ["title", "other field"], Body());

        var result = await harness.Client.UpdateAsync("things", "abc", update, CancellationToken.None);

        Assert.AreEqual(FirestoreWriteOutcome.Written, result.Outcome);
        var query = harness.Rest.Requests.Single().Uri.Query;
        StringAssert.Contains(query, "updateMask.fieldPaths=title");
        StringAssert.Contains(query, "updateMask.fieldPaths=other%20field");
        StringAssert.Contains(query, "currentDocument.updateTime=2026-12-12T12%3A00%3A00.5Z");
    }

    [TestMethod]
    [DataRow(HttpStatusCode.NotFound, """{"error":{"status":"NOT_FOUND"}}""", FirestoreWriteOutcome.NotFound)]
    [DataRow(HttpStatusCode.Conflict, """{"error":{"status":"ABORTED"}}""", FirestoreWriteOutcome.Changed)]
    [DataRow(HttpStatusCode.BadRequest, """{"error":{"status":"FAILED_PRECONDITION"}}""", FirestoreWriteOutcome.Changed)]
    public async Task AnUpdateThatMissesItsPreconditionWritesNothing(HttpStatusCode status, string body, FirestoreWriteOutcome expected)
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(status, body));
        var update = new FirestoreUpdate("2026-12-12T12:00:00.5Z", ["title"], Body());

        var result = await harness.Client.UpdateAsync("things", "abc", update, CancellationToken.None);

        Assert.AreEqual(expected, result.Outcome);
        Assert.IsNull(result.UpdateTime);
    }

    [TestMethod]
    public async Task AQueryReturnsTheDocumentsAndIgnoresTheReadTimeOfAnEmptyResult()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK,
            $$"""[{"document":{{Document}},"readTime":"2026-12-12T12:00:02Z"},{"readTime":"2026-12-12T12:00:02Z"}]"""));

        var documents = await harness.Client.QueryAsync(FirestoreQuery.StringRange("things", "date", "2027-03-13", "2027-03-14"), CancellationToken.None);

        Assert.HasCount(1, documents);
        var request = harness.Rest.Requests.Single();
        Assert.AreEqual(HttpMethod.Post, request.Method);
        Assert.EndsWith("/documents:runQuery", request.Uri.AbsolutePath);
        Assert.AreEqual(
            """{"structuredQuery":{"from":[{"collectionId":"things"}],"where":{"compositeFilter":{"op":"AND","filters":[""" +
            """{"fieldFilter":{"field":{"fieldPath":"date"},"op":"GREATER_THAN_OR_EQUAL","value":{"stringValue":"2027-03-13"}}},""" +
            """{"fieldFilter":{"field":{"fieldPath":"date"},"op":"LESS_THAN_OR_EQUAL","value":{"stringValue":"2027-03-14"}}}]}}}}""",
            request.Body);
    }

    [TestMethod]
    public async Task AQueryForAllDocumentsHasNoFilter()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, $"[{{\"document\":{Document}}}]"));

        var documents = await harness.Client.QueryAsync(FirestoreQuery.All("things"), CancellationToken.None);

        Assert.HasCount(1, documents);
        Assert.AreEqual("""{"structuredQuery":{"from":[{"collectionId":"things"}]}}""", harness.Rest.Requests.Single().Body);
    }

    [TestMethod]
    public async Task AQueryForAStringThatIsEqualFiltersOnOneField()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, """[{"readTime":"2026-12-12T12:00:02Z"}]"""));

        await harness.Client.QueryAsync(FirestoreQuery.StringEquals("things", "status", "approved"), CancellationToken.None);

        Assert.AreEqual(
            """{"structuredQuery":{"from":[{"collectionId":"things"}],"where":""" +
            """{"fieldFilter":{"field":{"fieldPath":"status"},"op":"EQUAL","value":{"stringValue":"approved"}}}}}""",
            harness.Rest.Requests.Single().Body);
    }

    [TestMethod]
    public async Task AQueryWithAFieldMaskAsksForOnlyThoseFields()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, """[{"readTime":"2026-12-12T12:00:02Z"}]"""));

        await harness.Client.QueryAsync(FirestoreQuery.StringInSelecting("things", "status", ["pending", "approved"], ["start", "end"]), CancellationToken.None);

        Assert.AreEqual(
            """{"structuredQuery":{"select":{"fields":[{"fieldPath":"start"},{"fieldPath":"end"}]},"from":[{"collectionId":"things"}],""" +
            "\"where\":{\"fieldFilter\":{\"field\":{\"fieldPath\":\"status\"},\"op\":\"IN\",\"value\":{\"arrayValue\":{\"values\":[{\"stringValue\":\"pending\"},{\"stringValue\":\"approved\"}]}}}}}}",
            harness.Rest.Requests.Single().Body);
    }

    [TestMethod]
    public void AFieldMaskAndValuesNeedAtLeastOneEach()
    {
        Assert.ThrowsExactly<ArgumentException>(() => FirestoreQuery.StringInSelecting("things", "status", ["approved"], []));
        Assert.ThrowsExactly<ArgumentException>(() => FirestoreQuery.StringInSelecting("things", "status", [], ["start"]));
    }

    [TestMethod]
    public async Task AQueryWithOnlyTheReadTimeFoundNothing()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, """[{"readTime":"2026-12-12T12:00:02Z"}]"""));

        var documents = await harness.Client.QueryAsync(FirestoreQuery.StringRange("things", "date", "a", "b"), CancellationToken.None);

        Assert.IsEmpty(documents);
    }

    [TestMethod]
    public async Task AnErrorInAQueryAnswerIsAProviderErrorEvenAfterValidRows()
    {
        using var onlyError = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK,
            """[{"error":{"code":503,"status":"UNAVAILABLE","message":"secret detail"}}]"""));
        using var afterRows = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK,
            "[{\"document\":" + Document + "},{\"error\":{\"code\":503,\"status\":\"UNAVAILABLE\"}}]"));

        var first = await Assert.ThrowsExactlyAsync<FirestoreException>(() =>
            onlyError.Client.QueryAsync(FirestoreQuery.StringRange("things", "date", "a", "b"), CancellationToken.None));
        var second = await Assert.ThrowsExactlyAsync<FirestoreException>(() =>
            afterRows.Client.QueryAsync(FirestoreQuery.StringRange("things", "date", "a", "b"), CancellationToken.None));

        Assert.AreEqual("provider-error", first.Category);
        Assert.AreEqual("provider-error", second.Category);
        Assert.DoesNotContain("secret", first.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("""[null]""")]
    [DataRow("""["text"]""")]
    [DataRow("""[{"readTime":"2026-12-12T12:00:02Z"},3]""")]
    public async Task AQueryAnswerWithAnEntryThatIsNotAnObjectIsUnusable(string body)
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, body));

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() =>
            harness.Client.QueryAsync(FirestoreQuery.StringRange("things", "date", "a", "b"), CancellationToken.None));

        Assert.AreEqual("invalid-response", exception.Category);
    }

    [TestMethod]
    public async Task AQueryThatDoesNotAnswerWithAnArrayIsUnusable()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, "{}"));

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() =>
            harness.Client.QueryAsync(FirestoreQuery.StringRange("things", "date", "a", "b"), CancellationToken.None));

        Assert.AreEqual("invalid-response", exception.Category);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.InternalServerError, "provider-error")]
    [DataRow(HttpStatusCode.Forbidden, "provider-error")]
    public async Task AFailureStatusIsReportedByCategoryOnly(HttpStatusCode status, string category)
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(status, """{"error":{"message":"secret detail"}}"""));

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Client.GetAsync("things", "abc", CancellationToken.None));

        Assert.AreEqual(category, exception.Category);
        Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ADocumentWithoutAnUpdateTimeIsUnusable()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, """{"name":"projects/p/databases/(default)/documents/things/abc"}"""));

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Client.GetAsync("things", "abc", CancellationToken.None));

        Assert.AreEqual("invalid-response", exception.Category);
    }

    [TestMethod]
    public async Task ATransportFailureIsANetworkFailure()
    {
        using var harness = new FirestoreHarness(_ => throw new HttpRequestException("secret detail"));

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Client.GetAsync("things", "abc", CancellationToken.None));

        Assert.AreEqual("network", exception.Category);
    }

    [TestMethod]
    public async Task ATokenTheMetadataServerRefusesIsReportedWithItsCategory()
    {
        using var harness = new FirestoreHarness(_ => StubHandler.Json(HttpStatusCode.OK, Document),
            _ => StubHandler.Json(HttpStatusCode.InternalServerError, "{}"));

        var exception = await Assert.ThrowsExactlyAsync<FirestoreException>(() => harness.Client.GetAsync("things", "abc", CancellationToken.None));

        Assert.AreEqual("provider-error", exception.Category);
        Assert.IsInstanceOfType<MetadataTokenException>(exception.InnerException);
        Assert.IsEmpty(harness.Rest.Requests);
    }
}
