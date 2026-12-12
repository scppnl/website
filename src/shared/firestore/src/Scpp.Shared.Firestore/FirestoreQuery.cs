using System.Buffers;
using System.Text.Json;

namespace Scpp.Shared.Firestore;

/// <summary>Structured queries for <see cref="FirestoreClient.QueryAsync"/>.</summary>
public static class FirestoreQuery
{
    /// <summary>
    /// The documents of a collection whose string field lies between two values, both included. A range on one field needs
    /// only the single-field index that Firestore creates itself.
    /// </summary>
    public static HttpContent StringRange(string collection, string field, string from, string to) =>
        Build(collection, writer => Where(writer, field, from, to));

    /// <summary>Every document of a collection.</summary>
    public static HttpContent All(string collection) => Build(collection, null);

    /// <summary>The documents of a collection whose string field equals a value. An equality on one field needs only the single-field index Firestore creates itself.</summary>
    public static HttpContent StringEquals(string collection, string field, string value) =>
        Build(collection, writer => {
            writer.WritePropertyName("where");
            Filter(writer, field, "EQUAL", value);
        });

    private static HttpContent Build(string collection, Action<Utf8JsonWriter>? where)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteStartObject("structuredQuery");
            From(writer, collection);
            where?.Invoke(writer);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return FirestoreContent.Json(buffer);
    }

    private static void Where(Utf8JsonWriter writer, string field, string from, string to)
    {
        writer.WriteStartObject("where");
        writer.WriteStartObject("compositeFilter");
        writer.WriteString("op", "AND");
        writer.WriteStartArray("filters");
        Filter(writer, field, "GREATER_THAN_OR_EQUAL", from);
        Filter(writer, field, "LESS_THAN_OR_EQUAL", to);
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void From(Utf8JsonWriter writer, string collection)
    {
        writer.WriteStartArray("from");
        writer.WriteStartObject();
        writer.WriteString("collectionId", collection);
        writer.WriteEndObject();
        writer.WriteEndArray();
    }
    private static void Filter(Utf8JsonWriter writer, string field, string op, string value)
    {
        writer.WriteStartObject();
        writer.WriteStartObject("fieldFilter");
        writer.WriteStartObject("field");
        writer.WriteString("fieldPath", field);
        writer.WriteEndObject();
        writer.WriteString("op", op);
        writer.WriteStartObject("value");
        writer.WriteString("stringValue", value);
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }
}
