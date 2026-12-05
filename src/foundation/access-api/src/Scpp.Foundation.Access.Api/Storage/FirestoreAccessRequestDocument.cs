using System.Buffers;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>
/// Writes a request as a Firestore REST document: every value is wrapped in its type (<c>stringValue</c>, <c>timestampValue</c>,
/// <c>mapValue</c>, ...). It is written by hand, because reflection-based serialization is not available in a Native AOT build.
/// </summary>
internal static class FirestoreAccessRequestDocument
{
    internal static HttpContent ToContent(AccessRequestRecord request)
    {
        var content = new ByteArrayContent(Write(request));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    private static byte[] Write(AccessRequestRecord request)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteStartObject("fields");
            WriteFields(writer, request);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static void WriteFields(Utf8JsonWriter writer, AccessRequestRecord request)
    {
        Map(writer, "requester", fields => WritePerson(fields, request.Requester));
        Array(writer, "locks", values => {
            foreach (var id in request.Locks) {
                Wrapped(values, "stringValue", EnumWireName.Of(id, AccessJsonContext.Default.AccessLockId));
            }
        });
        Instant(writer, "start", request.Start);
        Instant(writer, "end", request.End);
        Text(writer, "reason", request.Reason);
        Text(writer, "status", EnumWireName.Of(AccessRequestStatus.Pending, AccessJsonContext.Default.AccessRequestStatus));
        Instant(writer, "submittedAt", request.SubmittedAt);
        Array(writer, "history", values => {
            foreach (var entry in request.History) {
                MapElement(values, fields => WriteHistoryEntry(fields, entry));
            }
        });
        Instant(writer, "expiresAt", request.ExpiresAt);
    }

    private static void WritePerson(Utf8JsonWriter fields, AccessRequestPerson person)
    {
        Text(fields, "email", person.Email);
        if (person.Name is { } name) {
            Text(fields, "name", name);
        } else {
            Null(fields, "name");
        }
    }

    private static void WriteHistoryEntry(Utf8JsonWriter fields, AccessRequestHistoryRecord entry)
    {
        Text(fields, "event", EnumWireName.Of(entry.Event, AccessJsonContext.Default.AccessHistoryEvent));
        Instant(fields, "at", entry.At);
        fields.WriteStartObject("revised");
        fields.WriteBoolean("booleanValue", entry.Revised);
        fields.WriteEndObject();
    }

    /// <summary>An array element: <c>{ "stringValue": ... }</c>.</summary>
    private static void Wrapped(Utf8JsonWriter writer, string type, string value)
    {
        writer.WriteStartObject();
        writer.WriteString(type, value);
        writer.WriteEndObject();
    }

    private static void Text(Utf8JsonWriter writer, string name, string value)
    {
        writer.WriteStartObject(name);
        writer.WriteString("stringValue", value);
        writer.WriteEndObject();
    }

    private static void Null(Utf8JsonWriter writer, string name)
    {
        writer.WriteStartObject(name);
        writer.WriteNull("nullValue");
        writer.WriteEndObject();
    }

    /// <summary>A timestamp in UTC; Firestore keeps it as an instant.</summary>
    private static void Instant(Utf8JsonWriter writer, string name, DateTimeOffset value)
    {
        writer.WriteStartObject(name);
        writer.WriteString("timestampValue", value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture));
        writer.WriteEndObject();
    }

    /// <summary>A map field: <c>{ "name": { "mapValue": { "fields": ... } } }</c>.</summary>
    private static void Map(Utf8JsonWriter writer, string name, Action<Utf8JsonWriter> fields)
    {
        writer.WriteStartObject(name);
        MapValue(writer, fields);
        writer.WriteEndObject();
    }

    /// <summary>A map as an array element: <c>{ "mapValue": { "fields": ... } }</c>.</summary>
    private static void MapElement(Utf8JsonWriter writer, Action<Utf8JsonWriter> fields)
    {
        writer.WriteStartObject();
        MapValue(writer, fields);
        writer.WriteEndObject();
    }

    private static void MapValue(Utf8JsonWriter writer, Action<Utf8JsonWriter> fields)
    {
        writer.WriteStartObject("mapValue");
        writer.WriteStartObject("fields");
        fields(writer);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void Array(Utf8JsonWriter writer, string name, Action<Utf8JsonWriter> values)
    {
        writer.WriteStartObject(name);
        writer.WriteStartObject("arrayValue");
        writer.WriteStartArray("values");
        values(writer);
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }
}
