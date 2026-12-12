using System.Text.Json.Nodes;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>
/// The booking API's <c>booking-slots</c> collection in the stub Firestore, in the shape the booking API's README documents. It
/// answers a query with a range on the document id as Firestore does, and remembers nothing else.
/// </summary>
internal sealed class BookingSlotStub
{
    internal const string Collection = "booking-slots";

    private readonly Dictionary<string, JsonObject> documents = [];

    /// <summary>Holds a daypart, as the booking API writes it. The id is <c>{date}-{daypart}</c>.</summary>
    internal void Add(string date, string daypart, DateTimeOffset start, DateTimeOffset end, DateTimeOffset? expiresAt = null)
    {
        var fields = new JsonObject
        {
            ["bookingId"] = Text("3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b"),
            ["date"] = Text(date),
            ["daypart"] = Text(daypart),
            ["start"] = Instant(start),
            ["end"] = Instant(end),
            ["expiresAt"] = Instant(expiresAt ?? DateTimeOffset.UtcNow.AddYears(5)),
        };
        documents[$"{date}-{daypart}"] = fields;
    }

    /// <summary>Holds a daypart on a day at the venue by its hours, as the booking API does.</summary>
    internal void Add(DateOnly day, string daypart, int startHour, int endHour) =>
        Add(day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), daypart,
            FakeBookedSlots.At(day.Year, day.Month, day.Day, startHour), FakeBookedSlots.At(day.Year, day.Month, day.Day, endHour));

    /// <summary>The stored fields of a slot, to damage them.</summary>
    internal JsonObject Fields(string id) => documents[id];

    /// <summary>Stores a document as it is, under this id.</summary>
    internal void Put(string id, JsonObject fields) => documents[id] = fields;

    internal bool Handles(string queryBody) =>
        JsonNode.Parse(queryBody)?["structuredQuery"]?["from"]?[0]?["collectionId"]?.GetValue<string>() == Collection;

    /// <summary>The answer to a query with a range on the document id: one element per slot in it, or one without a document.</summary>
    internal string Query(string body)
    {
        var filters = JsonNode.Parse(body)!["structuredQuery"]!["where"]!["compositeFilter"]!["filters"]!.AsArray();
        var from = Bound(filters, "GREATER_THAN_OR_EQUAL");
        var before = Bound(filters, "LESS_THAN");
        var results = new JsonArray();
        foreach (var (id, fields) in documents.OrderBy(pair => pair.Key, StringComparer.Ordinal)) {
            if (string.CompareOrdinal(id, from) >= 0 && string.CompareOrdinal(id, before) < 0) {
                results.Add(new JsonObject
                {
                    ["document"] = new JsonObject
                    {
                        ["name"] = $"projects/test-project/databases/(default)/documents/{Collection}/{id}",
                        ["fields"] = JsonNode.Parse(fields.ToJsonString()),
                        ["createTime"] = "2026-12-01T00:00:00Z",
                        ["updateTime"] = "2026-12-01T00:00:00.000001Z",
                    },
                    ["readTime"] = "2026-12-05T10:00:00Z",
                });
            }
        }

        if (results.Count == 0) {
            results.Add(new JsonObject { ["readTime"] = "2026-12-05T10:00:00Z" });
        }

        return results.ToJsonString();
    }

    /// <summary>The id a bound names: the last segment of the document name it holds as a reference.</summary>
    private static string Bound(JsonArray filters, string op)
    {
        var filter = filters.Single(filter => filter!["fieldFilter"]!["op"]!.GetValue<string>() == op)!["fieldFilter"]!;
        Assert.AreEqual("__name__", filter["field"]!["fieldPath"]!.GetValue<string>(), "slots are selected by their id alone");
        return filter["value"]!["referenceValue"]!.GetValue<string>().Split('/')[^1];
    }

    private static JsonObject Text(string value) => new() { ["stringValue"] = value };

    private static JsonObject Instant(DateTimeOffset value) =>
        new() { ["timestampValue"] = value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture) };
}
