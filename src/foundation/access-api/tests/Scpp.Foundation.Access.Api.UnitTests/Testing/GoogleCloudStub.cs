using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>
/// Stands in for the metadata server and Firestore's REST API: an in-memory <c>access-requests</c> collection that creates,
/// reads, queries on <c>status</c> and updates with an update mask and an <c>updateTime</c> precondition like the real
/// service. Nothing leaves the process.
/// </summary>
internal sealed class GoogleCloudStub : HttpMessageHandler
{
    private const string DocumentsMarker = "/documents";
    private const string BoardNotificationCollection = "/access-request-board-notifications";
    private const string ConflictBody = """{"error":{"code":400,"message":"The request was rejected.","status":"FAILED_PRECONDITION"}}""";

    private readonly ConcurrentQueue<HttpStatusCode> firestoreStatuses = new();
    private readonly Dictionary<string, StubFirestoreDocument> documents = [];
    private readonly HashSet<string> boardNotificationClaims = [];
    private readonly Lock gate = new();
    private int metadataRequests;
    private int writes;
    private int conflictsToCause;
    private int failNextUpdate;
    private int deleteBeforeUpdate;
    private int updatesToSkip;

    /// <summary>The booking API's slot documents, which the access API reads.</summary>
    internal BookingSlotStub Slots { get; } = new();

    internal ConcurrentQueue<FirestoreCall> FirestoreCalls { get; } = new();

    internal int MetadataRequests => Volatile.Read(ref metadataRequests);

    /// <summary>The scopes the metadata server was asked for.</summary>
    internal ConcurrentQueue<string?> MetadataScopes { get; } = new();

    internal HttpStatusCode MetadataStatus { get; set; } = HttpStatusCode.OK;

    internal HttpStatusCode BoardNotificationStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>When set, Firestore cannot be reached at all.</summary>
    internal Exception? FirestoreFailure { get; set; }

    /// <summary>The statuses of the next Firestore answers, in order, instead of doing what was asked; after that it works normally.</summary>
    internal void FirestoreAnswers(params HttpStatusCode[] statuses)
    {
        foreach (var status in statuses) {
            firestoreStatuses.Enqueue(status);
        }
    }

    /// <summary>Another writer changes the document just before each of the next <paramref name="count"/> updates, so they fail their precondition.</summary>
    internal void ChangeBehindTheApi(int count) => Volatile.Write(ref conflictsToCause, count);

    /// <summary>
    /// The next <paramref name="count"/> updates go through untouched, whatever else is set up to make updates conflict or fail: the
    /// trouble starts with the one after them.
    /// </summary>
    internal void AfterUpdates(int count) => Volatile.Write(ref updatesToSkip, count);

    /// <summary>Puts a request in the collection as the API would have stored it.</summary>
    internal void Seed(AccessRequestRecord request)
    {
        var fields = JsonNode.Parse(FirestoreAccessRequestDocument.ToContent(request).ReadAsStringAsync().GetAwaiter().GetResult())!["fields"]!.AsObject();
        lock (gate) {
            documents[request.Id] = new(fields, NextVersion());
        }
    }

    /// <summary>The stored request, as the API reads it back; null when there is none.</summary>
    internal AccessRequestRecord? Stored(string id)
    {
        lock (gate) {
            if (!documents.TryGetValue(id, out var document)) {
                return null;
            }

            using var wire = System.Text.Json.JsonDocument.Parse(Wire(id, document).ToJsonString());
            return FirestoreAccessRequestReader.Read(wire.RootElement).Request;
        }
    }

    /// <summary>The version (Firestore's <c>updateTime</c>) of the stored request, as a manager who just loaded it would have it; null when there is none.</summary>
    internal string? Revision(string id)
    {
        lock (gate) {
            return documents.TryGetValue(id, out var document) ? document.UpdateTime : null;
        }
    }

    /// <summary>The fields of a stored document as the REST API shows them, for tests of the stored shape.</summary>
    internal JsonObject? StoredFields(string id)
    {
        lock (gate) {
            return documents.TryGetValue(id, out var document) ? JsonNode.Parse(document.Fields.ToJsonString())!.AsObject() : null;
        }
    }

    /// <summary>The document is deleted (its retention ended) just before the next update arrives.</summary>
    internal void DeleteBehindTheApi() => Volatile.Write(ref deleteBeforeUpdate, 1);

    /// <summary>The next update fails with this status, whatever it asked for.</summary>
    internal void FailNextUpdate(HttpStatusCode status) => Volatile.Write(ref failNextUpdate, (int)status);

    /// <summary>Replaces one value of a stored field with something the API never writes, as a damaged document would have.</summary>
    internal void CorruptStored(string id, string field, string valueType, string value)
    {
        lock (gate) {
            documents[id].Fields[field] = new JsonObject { [valueType] = value };
        }
    }

    /// <summary>How many transactions were begun, and how many of them were given up with a rollback.</summary>
    internal int TransactionsBegun => Volatile.Read(ref transactionsBegun);

    internal int TransactionsRolledBack => Volatile.Read(ref transactionsRolledBack);

    /// <summary>When set, a transaction cannot be begun: Firestore answers with this status.</summary>
    internal HttpStatusCode? BeginTransactionStatus { get; set; }

    /// <summary>When set, giving a transaction up fails: Firestore answers with this status.</summary>
    internal HttpStatusCode? RollbackStatus { get; set; }

    /// <summary>How many writes (creates and updates) reached the stored documents.</summary>
    internal int Writes => Volatile.Read(ref writes);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        if (uri is { Host: "metadata.google.internal", AbsolutePath: "/computeMetadata/v1/instance/service-accounts/default/token" }) {
            return Metadata(request, uri);
        }

        if (uri is { Host: "firestore.googleapis.com" } && uri.AbsolutePath.Contains(DocumentsMarker, StringComparison.Ordinal)) {
            return await FirestoreAsync(request, uri, cancellationToken);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private HttpResponseMessage Metadata(HttpRequestMessage request, Uri uri)
    {
        Interlocked.Increment(ref metadataRequests);
        var query = QueryHelpers.ParseQuery(uri.Query);
        MetadataScopes.Enqueue(query.TryGetValue("scopes", out var scopes) ? scopes.ToString() : null);
        return request.Headers.Contains("Metadata-Flavor") && MetadataStatus == HttpStatusCode.OK
            ? Json(HttpStatusCode.OK, """{"access_token":"service-account-token","expires_in":3600,"token_type":"Bearer"}""")
            : new HttpResponseMessage(MetadataStatus == HttpStatusCode.OK ? HttpStatusCode.Forbidden : MetadataStatus);
    }

    private async Task<HttpResponseMessage> FirestoreAsync(HttpRequestMessage request, Uri uri, CancellationToken cancellationToken)
    {
        var query = QueryHelpers.ParseQuery(uri.Query);
        var target = uri.AbsolutePath[(uri.AbsolutePath.IndexOf(DocumentsMarker, StringComparison.Ordinal) + DocumentsMarker.Length)..];
        if (target == BoardNotificationCollection && request.Method == HttpMethod.Post) {
            lock (gate) {
                if (BoardNotificationStatus != HttpStatusCode.OK) {
                    return Json(BoardNotificationStatus, "{}");
                }

                return boardNotificationClaims.Add(query["documentId"].ToString())
                    ? Json(HttpStatusCode.OK, """{"updateTime":"2026-12-06T10:00:00Z"}""")
                    : Json(HttpStatusCode.Conflict, """{"error":{"code":409,"status":"ALREADY_EXISTS"}}""");
            }
        }

        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        if (target is ":beginTransaction" or ":rollback") {
            return Transaction(target);
        }

        var documentId = query.TryGetValue("documentId", out var found) ? found.ToString() : null;
        FirestoreCalls.Enqueue(target == ":commit" ? CommittedCreate(uri, request, body) : new(
            documentId,
            uri.AbsolutePath,
            request.Headers.Authorization?.ToString(),
            body,
            request.Method.Method,
            uri.Query));
        if (FirestoreFailure is not null) {
            throw FirestoreFailure;
        }

        if (firestoreStatuses.TryDequeue(out var status)) {
            return Json(status, "{}");
        }

        lock (gate) {
            return target switch
            {
                ":runQuery" when Slots.Handles(body) => Json(HttpStatusCode.OK, Slots.Query(body)),
                ":runQuery" => RunQuery(body),
                ":commit" => Commit(body),
                "/access-requests" when request.Method == HttpMethod.Post => Create(documentId!, body),
                _ when request.Method == HttpMethod.Get => Read(IdOf(target)),
                _ when request.Method == HttpMethod.Patch => Update(IdOf(target), query, body),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        }
    }

    /// <summary>A transaction is begun, or given up; nothing is locked, because the stub is answering one request at a time.</summary>
    private HttpResponseMessage Transaction(string target)
    {
        if (target == ":rollback") {
            Interlocked.Increment(ref transactionsRolledBack);
            return Json(RollbackStatus ?? HttpStatusCode.OK, "{}");
        }

        if (BeginTransactionStatus is { } status) {
            return Json(status, "{}");
        }

        return Json(HttpStatusCode.OK, $$"""{"transaction":"dHJhbnNhY3Rpb24{{Interlocked.Increment(ref transactionsBegun)}}="}""");
    }

    /// <summary>
    /// A commit of one create, as the call the create used to be: the id, the collection's path and the document's fields, which is
    /// what the tests of what is stored look at.
    /// </summary>
    private static FirestoreCall CommittedCreate(Uri uri, HttpRequestMessage request, string body)
    {
        var update = JsonNode.Parse(body)!["writes"]![0]!["update"]!;
        var id = update["name"]!.GetValue<string>().Split('/')[^1];
        var collection = uri.AbsolutePath[..uri.AbsolutePath.LastIndexOf(':')] + "/access-requests";
        return new(id, collection, request.Headers.Authorization?.ToString(),
            new JsonObject { ["fields"] = JsonNode.Parse(update["fields"]!.ToJsonString()) }.ToJsonString(), "POST", $"?documentId={id}");
    }

    /// <summary>A commit of one create that must not exist yet, as Firestore applies it: all or nothing.</summary>
    private HttpResponseMessage Commit(string body)
    {
        var write = JsonNode.Parse(body)!["writes"]![0]!;
        var id = write["update"]!["name"]!.GetValue<string>().Split('/')[^1];
        if (documents.ContainsKey(id)) {
            return Json(HttpStatusCode.Conflict, """{"error":{"code":409,"status":"ALREADY_EXISTS"}}""");
        }

        var created = new StubFirestoreDocument(write["update"]!["fields"]!.DeepClone().AsObject(), NextVersion());
        documents[id] = created;
        Interlocked.Increment(ref writes);
        return Json(HttpStatusCode.OK, $$"""{"writeResults":[{"updateTime":"{{created.UpdateTime}}"}],"commitTime":"{{created.UpdateTime}}"}""");
    }

    private static string IdOf(string target) => Uri.UnescapeDataString(target[(target.LastIndexOf('/') + 1)..]);

    private HttpResponseMessage Create(string id, string body)
    {
        if (documents.ContainsKey(id)) {
            return Json(HttpStatusCode.Conflict, """{"error":{"code":409,"status":"ALREADY_EXISTS"}}""");
        }

        var created = new StubFirestoreDocument(JsonNode.Parse(body)!["fields"]!.AsObject(), NextVersion());
        documents[id] = created;
        Interlocked.Increment(ref writes);
        return Json(HttpStatusCode.OK, Wire(id, created).ToJsonString());
    }

    private HttpResponseMessage Read(string id) =>
        documents.TryGetValue(id, out var document)
            ? Json(HttpStatusCode.OK, Wire(id, document).ToJsonString())
            : Json(HttpStatusCode.NotFound, """{"error":{"code":404,"status":"NOT_FOUND"}}""");

    /// <summary>A query on the collection with at most one equality filter, answered as Firestore does: one element per document, or one without a document.</summary>
    private HttpResponseMessage RunQuery(string body)
    {
        var filter = JsonNode.Parse(body)!["structuredQuery"]!["where"]?["fieldFilter"];
        var results = new JsonArray();
        foreach (var (id, document) in documents.OrderBy(pair => pair.Key, StringComparer.Ordinal)) {
            if (filter is null || document.Fields[filter["field"]!["fieldPath"]!.GetValue<string>()]?["stringValue"]?.GetValue<string>() == filter["value"]!["stringValue"]!.GetValue<string>()) {
                results.Add(new JsonObject { ["document"] = Wire(id, document), ["readTime"] = "2026-12-05T10:00:00Z" });
            }
        }

        if (results.Count == 0) {
            results.Add(new JsonObject { ["readTime"] = "2026-12-05T10:00:00Z" });
        }

        return Json(HttpStatusCode.OK, results.ToJsonString());
    }

    /// <summary>A patch with an update mask: the fields named in the mask are replaced by the body's, or removed when the body has none.</summary>
    private HttpResponseMessage Update(string id, Dictionary<string, Microsoft.Extensions.Primitives.StringValues> query, string body)
    {
        var skipped = Volatile.Read(ref updatesToSkip) > 0;
        if (skipped) {
            Interlocked.Decrement(ref updatesToSkip);
        } else if (Interlocked.Exchange(ref deleteBeforeUpdate, 0) == 1) {
            documents.Remove(id);
        }

        if (!documents.TryGetValue(id, out var document)) {
            return Json(HttpStatusCode.NotFound, """{"error":{"code":404,"status":"NOT_FOUND"}}""");
        }

        if (!skipped) {
            if (Interlocked.Exchange(ref failNextUpdate, 0) is var failure and > 0) {
                return Json((HttpStatusCode)failure, "{}");
            }

            if (Interlocked.Decrement(ref conflictsToCause) >= 0) {
                document.UpdateTime = NextVersion();
            } else {
                Interlocked.Exchange(ref conflictsToCause, 0);
            }
        }

        if (!query.TryGetValue("currentDocument.updateTime", out var expected) || expected.ToString() != document.UpdateTime) {
            return Json(HttpStatusCode.BadRequest, ConflictBody);
        }

        var sent = JsonNode.Parse(body)!["fields"]!.AsObject();
        foreach (var path in query["updateMask.fieldPaths"].OfType<string>()) {
            document.Fields.Remove(path);
            if (sent[path] is { } value) {
                document.Fields[path] = JsonNode.Parse(value.ToJsonString());
            }
        }

        document.UpdateTime = NextVersion();
        Interlocked.Increment(ref writes);
        return Json(HttpStatusCode.OK, Wire(id, document).ToJsonString());
    }

    private static JsonObject Wire(string id, StubFirestoreDocument document) => new()
    {
        ["name"] = $"projects/test-project/databases/(default)/documents/access-requests/{id}",
        ["fields"] = JsonNode.Parse(document.Fields.ToJsonString()),
        ["createTime"] = "2026-12-01T00:00:00Z",
        ["updateTime"] = document.UpdateTime,
    };

    private string NextVersion() =>
        new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Interlocked.Increment(ref versions)).ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);

    private int versions;

    private int transactionsBegun;

    private int transactionsRolledBack;

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
