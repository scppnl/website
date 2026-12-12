using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>
/// An in-memory stand-in for Firestore's REST API, with the preconditions the booking API relies on: creates with
/// <c>currentDocument.exists=false</c>, updates with <c>currentDocument.updateTime</c> and string range queries.
/// </summary>
internal sealed class FakeFirestore : HttpMessageHandler
{
    private readonly Dictionary<string, (JsonObject Fields, string UpdateTime)> documents = [];
    private int version;

    internal List<(HttpMethod Method, Uri Uri, string? Body)> Requests { get; } = [];

    /// <summary>When set, every request answers with this status and no document.</summary>
    internal HttpStatusCode? Fail { get; set; }

    /// <summary>When set, a request for which it returns true answers with a 500.</summary>
    internal Func<HttpMethod, Uri, bool>? FailWhen { get; set; }

    internal IReadOnlyList<string> Ids(string collection) =>
        [.. documents.Keys.Where(key => key.StartsWith(collection + "/", StringComparison.Ordinal)).Select(key => key[(collection.Length + 1)..]).Order()];

    internal JsonObject Fields(string collection, string id) => (JsonObject)documents[$"{collection}/{id}"].Fields.DeepClone();

    internal void Seed(string collection, string id, JsonObject fields) => documents[$"{collection}/{id}"] = (fields, NextVersion());

    internal void Remove(string collection, string id) => documents.Remove($"{collection}/{id}");

    /// <summary>Holds a daypart the way pull request 2 will: a slot document with the shape of the README.</summary>
    internal void SeedSlot(string date, string daypart, string expiresAt = "2099-01-01T00:00:00Z") =>
        Seed("booking-slots", $"{date}-{daypart}", new JsonObject
        {
            ["bookingId"] = new JsonObject { ["stringValue"] = "11111111-1111-4111-8111-111111111111" },
            ["date"] = new JsonObject { ["stringValue"] = date },
            ["daypart"] = new JsonObject { ["stringValue"] = daypart },
            ["start"] = new JsonObject { ["timestampValue"] = "2099-01-01T07:00:00Z" },
            ["end"] = new JsonObject { ["timestampValue"] = "2099-01-01T11:00:00Z" },
            ["expiresAt"] = new JsonObject { ["timestampValue"] = expiresAt },
        });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request.Method, request.RequestUri!, body));
        if (Fail is { } status || FailWhen?.Invoke(request.Method, request.RequestUri!) == true) {
            return Json(Fail ?? HttpStatusCode.InternalServerError, """{"error":{"status":"INTERNAL","message":"secret detail"}}""");
        }

        var path = request.RequestUri!.AbsolutePath;
        if (request.Method == HttpMethod.Post && path.EndsWith(":runQuery", StringComparison.Ordinal)) {
            return Query(JsonNode.Parse(body!)!["structuredQuery"]!);
        }

        var key = path[(path.IndexOf("/documents/", StringComparison.Ordinal) + "/documents/".Length)..];
        var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
        if (request.Method == HttpMethod.Get) {
            return documents.TryGetValue(key, out var found) ? Json(HttpStatusCode.OK, Document(key, found).ToJsonString()) : Json(HttpStatusCode.NotFound, """{"error":{"status":"NOT_FOUND"}}""");
        }

        return query["currentDocument.exists"] == "false" ? Create(key, body!) : Update(key, query, body!);
    }

    private HttpResponseMessage Create(string key, string body)
    {
        if (documents.ContainsKey(key)) {
            return Json(HttpStatusCode.Conflict, """{"error":{"status":"ALREADY_EXISTS"}}""");
        }

        var stored = (JsonNode.Parse(body)!["fields"]!.AsObject(), NextVersion());
        documents[key] = stored;
        return Json(HttpStatusCode.OK, Document(key, stored).ToJsonString());
    }

    private HttpResponseMessage Update(string key, System.Collections.Specialized.NameValueCollection query, string body)
    {
        if (!documents.TryGetValue(key, out var current)) {
            return Json(HttpStatusCode.NotFound, """{"error":{"status":"NOT_FOUND"}}""");
        }

        if (query["currentDocument.updateTime"] != current.UpdateTime) {
            return Json(HttpStatusCode.BadRequest, """{"error":{"status":"FAILED_PRECONDITION"}}""");
        }

        var incoming = JsonNode.Parse(body)!["fields"]!.AsObject();
        foreach (var path in query.GetValues("updateMask.fieldPaths") ?? []) {
            current.Fields.Remove(path);
            if (incoming[path] is { } value) {
                current.Fields[path] = value.DeepClone();
            }
        }

        var updated = (current.Fields, NextVersion());
        documents[key] = updated;
        return Json(HttpStatusCode.OK, Document(key, updated).ToJsonString());
    }

    private HttpResponseMessage Query(JsonNode structuredQuery)
    {
        var collection = structuredQuery["from"]![0]!["collectionId"]!.GetValue<string>();
        var filters = structuredQuery["where"]!["compositeFilter"]!["filters"]!.AsArray().Select(filter => filter!["fieldFilter"]!).ToList();
        var results = new JsonArray();
        foreach (var (key, document) in documents.Where(pair => pair.Key.StartsWith(collection + "/", StringComparison.Ordinal))) {
            if (filters.All(filter => Matches(document.Fields, filter))) {
                results.Add(new JsonObject { ["document"] = Document(key, document), ["readTime"] = "2026-12-12T12:00:00Z" });
            }
        }

        if (results.Count == 0) {
            results.Add(new JsonObject { ["readTime"] = "2026-12-12T12:00:00Z" });
        }

        return Json(HttpStatusCode.OK, results.ToJsonString());
    }

    private static bool Matches(JsonObject fields, JsonNode filter)
    {
        var actual = fields[filter["field"]!["fieldPath"]!.GetValue<string>()]?["stringValue"]?.GetValue<string>();
        var wanted = filter["value"]!["stringValue"]!.GetValue<string>();
        var order = string.CompareOrdinal(actual, wanted);
        return filter["op"]!.GetValue<string>() switch
        {
            "GREATER_THAN_OR_EQUAL" => actual is not null && order >= 0,
            "LESS_THAN_OR_EQUAL" => actual is not null && order <= 0,
            _ => throw new NotSupportedException(),
        };
    }

    private static JsonObject Document(string key, (JsonObject Fields, string UpdateTime) document) => new()
    {
        ["name"] = $"projects/scpp-test-project/databases/(default)/documents/{key}",
        ["fields"] = document.Fields.DeepClone(),
        ["createTime"] = "2026-12-12T12:00:00Z",
        ["updateTime"] = document.UpdateTime,
    };

    private string NextVersion() => $"2026-12-12T12:00:00.{++version:D6}Z";

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
