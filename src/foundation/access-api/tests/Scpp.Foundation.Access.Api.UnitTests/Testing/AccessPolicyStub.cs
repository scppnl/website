using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Primitives;
using Scpp.Foundation.Access.Api.Policies;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>
/// The <c>access-policies</c> collection. Its calls are kept apart from those on the access requests, and it fails on its own knobs,
/// so a test about storing a request is not answered by the read of the policy first. The caller holds the lock.
/// </summary>
internal sealed class AccessPolicyStub
{
    internal const string Collection = "access-policies";

    private readonly Dictionary<string, StubFirestoreDocument> documents = [];
    private int versions;

    internal ConcurrentQueue<FirestoreCall> Calls { get; } = new();

    internal HttpStatusCode? Status { get; set; }

    internal Exception? Failure { get; set; }

    /// <summary>Runs before a write is applied, so a test can have somebody else write first.</summary>
    internal Action? BeforeWrite { get; set; }

    internal int Writes { get; private set; }

    internal void Seed(AccessRequestCategory category, AccessPolicyRules rules, AccessRequestPerson? by = null)
    {
        var content = AccessPolicyDocument.ToContent(rules, by ?? AccessRequests.Karin, new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var fields = JsonNode.Parse(content.ReadAsStringAsync().GetAwaiter().GetResult())!["fields"]!.AsObject();
        documents[AccessPolicyStore.IdOf(category)] = new(fields, NextVersion());
    }

    internal void Put(string id, JsonObject fields) => documents[id] = new(fields, NextVersion());

    internal string? Revision(string id) => documents.TryGetValue(id, out var document) ? document.UpdateTime : null;

    internal JsonObject? Fields(string id) => documents.TryGetValue(id, out var document) ? document.Fields : null;

    internal HttpResponseMessage Get(string id) =>
        documents.TryGetValue(id, out var document)
            ? GoogleCloudStub.Json(HttpStatusCode.OK, Wire(id, document).ToJsonString())
            : GoogleCloudStub.Json(HttpStatusCode.NotFound, """{"error":{"code":404,"status":"NOT_FOUND"}}""");

    internal string Query(string body)
    {
        var filters = JsonNode.Parse(body)!["structuredQuery"]!["where"]?["compositeFilter"]!["filters"]!.AsArray();
        var results = new JsonArray();
        foreach (var (id, document) in documents.OrderBy(pair => pair.Key, StringComparer.Ordinal)) {
            if (filters is null || IsInRange(id, filters)) {
                results.Add(new JsonObject { ["document"] = Wire(id, document), ["readTime"] = "2026-12-05T10:00:00Z" });
            }
        }

        if (results.Count == 0) {
            results.Add(new JsonObject { ["readTime"] = "2026-12-05T10:00:00Z" });
        }

        return results.ToJsonString();
    }

    internal HttpResponseMessage Patch(string id, Dictionary<string, StringValues> query, string body)
    {
        BeforeWrite?.Invoke();
        var sent = JsonNode.Parse(body)!["fields"]!.AsObject();
        documents.TryGetValue(id, out var document);
        if (query.TryGetValue("currentDocument.exists", out var exists) && exists.ToString() == "false") {
            if (document is not null) {
                return GoogleCloudStub.Json(HttpStatusCode.Conflict, """{"error":{"code":409,"status":"ALREADY_EXISTS"}}""");
            }

            document = new StubFirestoreDocument(JsonNode.Parse(sent.ToJsonString())!.AsObject(), "");
            documents[id] = document;
        } else {
            if (document is null) {
                return GoogleCloudStub.Json(HttpStatusCode.NotFound, """{"error":{"code":404,"status":"NOT_FOUND"}}""");
            }

            if (query["currentDocument.updateTime"].ToString() != document.UpdateTime) {
                return GoogleCloudStub.Json(HttpStatusCode.BadRequest, """{"error":{"code":400,"status":"FAILED_PRECONDITION"}}""");
            }

            foreach (var path in query["updateMask.fieldPaths"].OfType<string>()) {
                document.Fields.Remove(path);
                if (sent[path] is { } value) {
                    document.Fields[path] = JsonNode.Parse(value.ToJsonString());
                }
            }
        }

        document.UpdateTime = NextVersion();
        Writes++;
        return GoogleCloudStub.Json(HttpStatusCode.OK, Wire(id, document).ToJsonString());
    }

    private static bool IsInRange(string id, JsonArray filters) =>
        filters.All(filter => {
            var field = filter!["fieldFilter"]!;
            var bound = field["value"]!["referenceValue"]!.GetValue<string>().Split('/')[^1];
            return field["op"]!.GetValue<string>() == "LESS_THAN"
                ? string.CompareOrdinal(id, bound) < 0
                : string.CompareOrdinal(id, bound) >= 0;
        });

    private static JsonObject Wire(string id, StubFirestoreDocument document) => new()
    {
        ["name"] = $"projects/test-project/databases/(default)/documents/{Collection}/{id}",
        ["fields"] = JsonNode.Parse(document.Fields.ToJsonString()),
        ["createTime"] = "2026-12-01T00:00:00Z",
        ["updateTime"] = document.UpdateTime,
    };

    private string NextVersion() =>
        new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(++versions)
            .ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);
}
