using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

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

    private readonly List<StubTransactionRead> transactionReads = [];

    internal BookingSlotStub Slots { get; } = new();

    internal AccessPolicyStub Policies { get; } = new();

    /// <summary>Runs before a commit is applied, so a test can line up two transactions or change something in between.</summary>
    internal Func<Task>? BeforeCommitAsync { get; set; }

    internal ConcurrentQueue<FirestoreCall> FirestoreCalls { get; } = new();

    internal int MetadataRequests => Volatile.Read(ref metadataRequests);

    internal ConcurrentQueue<string?> MetadataScopes { get; } = new();

    internal HttpStatusCode MetadataStatus { get; set; } = HttpStatusCode.OK;

    internal HttpStatusCode BoardNotificationStatus { get; set; } = HttpStatusCode.OK;

    internal Exception? FirestoreFailure { get; set; }

    internal void FirestoreAnswers(params HttpStatusCode[] statuses)
    {
        foreach (var status in statuses) {
            firestoreStatuses.Enqueue(status);
        }
    }

    internal void ChangeBehindTheApi(int count) => Volatile.Write(ref conflictsToCause, count);

    internal void AfterUpdates(int count) => Volatile.Write(ref updatesToSkip, count);

    internal void Seed(AccessRequestRecord request)
    {
        var fields = JsonNode.Parse(FirestoreAccessRequestDocument.ToContent(request).ReadAsStringAsync().GetAwaiter().GetResult())!["fields"]!.AsObject();
        lock (gate) {
            documents[request.Id] = new(fields, NextVersion());
        }
    }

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

    internal string? Revision(string id)
    {
        lock (gate) {
            return documents.TryGetValue(id, out var document) ? document.UpdateTime : null;
        }
    }

    internal JsonObject? StoredFields(string id)
    {
        lock (gate) {
            return documents.TryGetValue(id, out var document) ? JsonNode.Parse(document.Fields.ToJsonString())!.AsObject() : null;
        }
    }

    internal void DeleteBehindTheApi() => Volatile.Write(ref deleteBeforeUpdate, 1);

    internal void FailNextUpdate(HttpStatusCode status) => Volatile.Write(ref failNextUpdate, (int)status);

    internal void CorruptStored(string id, string field, string valueType, string value)
    {
        lock (gate) {
            documents[id].Fields[field] = new JsonObject { [valueType] = value };
        }
    }

    internal int TransactionsBegun => Volatile.Read(ref transactionsBegun);

    internal int TransactionsRolledBack => Volatile.Read(ref transactionsRolledBack);

    internal HttpStatusCode? BeginTransactionStatus { get; set; }

    internal HttpStatusCode? RollbackStatus { get; set; }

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

        if (IsAboutPolicies(target, body)) {
            return Policy(request, uri, target, query, body);
        }

        if (target == ":commit" && BeforeCommitAsync is { } beforeCommit) {
            await beforeCommit();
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
                ":runQuery" => Recorded(body, RunQuery),
                ":commit" => Commit(body),
                "/access-requests" when request.Method == HttpMethod.Post => Create(documentId!, body),
                _ when request.Method == HttpMethod.Get => Read(IdOf(target)),
                _ when request.Method == HttpMethod.Patch => Update(IdOf(target), query, body),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        }
    }

    private static bool IsAboutPolicies(string target, string body) =>
        target.StartsWith($"/{AccessPolicyStub.Collection}", StringComparison.Ordinal) ||
        (target == ":runQuery" &&
            JsonNode.Parse(body)?["structuredQuery"]?["from"]?[0]?["collectionId"]?.GetValue<string>() == AccessPolicyStub.Collection);

    private HttpResponseMessage Policy(
        HttpRequestMessage request, Uri uri, string target, Dictionary<string, Microsoft.Extensions.Primitives.StringValues> query, string body)
    {
        Policies.Calls.Enqueue(new(null, uri.AbsolutePath, request.Headers.Authorization?.ToString(), body, request.Method.Method, uri.Query));
        if (Policies.Failure is not null) {
            throw Policies.Failure;
        }

        if (Policies.Status is { } status) {
            return Json(status, "{}");
        }

        lock (gate) {
            if (target == ":runQuery") {
                return Recorded(body, policyQuery => Json(HttpStatusCode.OK, Policies.Query(policyQuery)));
            }

            return request.Method == HttpMethod.Patch ? Policies.Patch(IdOf(target), query, body) : Policies.Get(IdOf(target));
        }
    }

    /// <summary>Notes what a query in a transaction answered. The caller holds the lock.</summary>
    private HttpResponseMessage Recorded(string body, Func<string, HttpResponseMessage> run)
    {
        var response = run(body);
        if (JsonNode.Parse(body)!["transaction"]?.GetValue<string>() is { } transaction) {
            transactionReads.Add(new(transaction, body, response.Content.ReadAsStringAsync().GetAwaiter().GetResult()));
        }

        return response;
    }

    /// <summary>As Firestore: a commit is aborted when what the transaction read has changed since.</summary>
    private bool IsOutdated(string transaction) =>
        transactionReads.Where(read => read.Transaction == transaction).Any(read => {
            var now = IsAboutPolicies(":runQuery", read.Query)
                ? Policies.Query(read.Query)
                : RunQuery(read.Query).Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return now != read.Answer;
        });

    /// <summary>Nothing is locked: a transaction that read what another changed is aborted at its commit.</summary>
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

    private static FirestoreCall CommittedCreate(Uri uri, HttpRequestMessage request, string body)
    {
        var update = JsonNode.Parse(body)!["writes"]![0]!["update"]!;
        var id = update["name"]!.GetValue<string>().Split('/')[^1];
        var collection = uri.AbsolutePath[..uri.AbsolutePath.LastIndexOf(':')] + "/access-requests";
        return new(id, collection, request.Headers.Authorization?.ToString(),
            new JsonObject { ["fields"] = JsonNode.Parse(update["fields"]!.ToJsonString()) }.ToJsonString(), "POST", $"?documentId={id}");
    }

    private HttpResponseMessage Commit(string body)
    {
        var commit = JsonNode.Parse(body)!;
        if (commit["transaction"]?.GetValue<string>() is { } transaction && IsOutdated(transaction)) {
            return Json(HttpStatusCode.Conflict, """{"error":{"code":409,"status":"ABORTED"}}""");
        }

        var write = commit["writes"]![0]!;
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

    private HttpResponseMessage RunQuery(string body)
    {
        var filter = JsonNode.Parse(body)!["structuredQuery"]!["where"]?["fieldFilter"];
        var results = new JsonArray();
        foreach (var (id, document) in documents.OrderBy(pair => pair.Key, StringComparer.Ordinal)) {
            if (filter is null || TextAt(document.Fields, filter["field"]!["fieldPath"]!.GetValue<string>()) == filter["value"]!["stringValue"]!.GetValue<string>()) {
                results.Add(new JsonObject { ["document"] = Wire(id, document), ["readTime"] = "2026-12-05T10:00:00Z" });
            }
        }

        if (results.Count == 0) {
            results.Add(new JsonObject { ["readTime"] = "2026-12-05T10:00:00Z" });
        }

        return Json(HttpStatusCode.OK, results.ToJsonString());
    }

    /// <summary>A field path such as <c>requester.email</c> goes through the maps.</summary>
    private static string? TextAt(JsonObject fields, string path)
    {
        var parts = path.Split('.');
        JsonNode? value = fields[parts[0]];
        foreach (var part in parts.Skip(1)) {
            value = value?["mapValue"]?["fields"]?[part];
        }

        return value?["stringValue"]?.GetValue<string>();
    }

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

    internal static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
