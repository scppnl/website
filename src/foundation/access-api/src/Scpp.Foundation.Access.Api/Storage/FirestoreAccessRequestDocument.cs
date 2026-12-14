using System.Buffers;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Scpp.Foundation.Access.Api.Serialization;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>
/// Writes a request as a Firestore REST document: every value is wrapped in its type (<c>stringValue</c>, <c>timestampValue</c>,
/// <c>mapValue</c>, ...). It is written by hand, because reflection-based serialization is not available in a Native AOT build.
/// </summary>
internal static class FirestoreAccessRequestDocument
{
    /// <summary>The names of the fields a decision changes, which is what an update writes and nothing else.</summary>
    internal static readonly string[] DecisionFields = ["status", "decision", "lockAccess", "history"];

    /// <summary>The whole document, for a new request.</summary>
    internal static HttpContent ToContent(AccessRequestRecord request) => Content(writer => WriteFields(writer, request));

    /// <summary>
    /// Only the <see cref="DecisionFields"/>. Sent with an update mask naming all of them, so a pending request (which has no
    /// <c>decision</c>) removes the field.
    /// </summary>
    internal static HttpContent ToDecisionContent(AccessRequestRecord request) => Content(writer => WriteDecisionFields(writer, request));

    internal static HttpContent ToExpirationContent(DateTimeOffset expiresAt) => Content(writer => Instant(writer, "expiresAt", expiresAt));

    private static ByteArrayContent Content(Action<Utf8JsonWriter> fields)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteStartObject("fields");
            fields(writer);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        var content = new ByteArrayContent(buffer.WrittenSpan.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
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
        if (request.Category is { } category) {
            Text(writer, "category", EnumWireName.Of(category, AccessJsonContext.Default.AccessRequestCategory));
        }
        Instant(writer, "submittedAt", request.SubmittedAt);
        WriteDecisionFields(writer, request);
        Instant(writer, "expiresAt", request.ExpiresAt);
    }

    private static void WriteDecisionFields(Utf8JsonWriter writer, AccessRequestRecord request)
    {
        Text(writer, "status", EnumWireName.Of(request.Status, AccessJsonContext.Default.AccessRequestStatus));
        if (request.Decision is { } decision) {
            Map(writer, "decision", fields => WriteDecision(fields, decision));
        }

        if (request.LockAccess is { } access) {
            Map(writer, "lockAccess", fields => WriteLockAccess(fields, access));
        }

        Array(writer, "history", values => {
            foreach (var entry in request.History) {
                MapElement(values, fields => WriteHistoryEntry(fields, entry));
            }
        });
    }

    private static void WriteLockAccess(Utf8JsonWriter fields, AccessRequestLockAccessRecord access)
    {
        Integer(fields, "boldUserId", access.BoldUserId);
        Array(fields, "locks", values => {
            foreach (var share in access.Locks) {
                MapElement(values, shareFields => WriteLockShare(shareFields, share));
            }
        });
    }

    private static void WriteLockShare(Utf8JsonWriter fields, AccessRequestLockShareRecord share)
    {
        Text(fields, "lock", EnumWireName.Of(share.Lock, AccessJsonContext.Default.AccessLockId));
        Text(fields, "state", EnumWireName.Of(share.State, AccessJsonContext.Default.AccessLockShareState));
        if (share.ShareId is { } shareId) {
            Integer(fields, "shareId", shareId);
        }
    }

    private static void WriteDecision(Utf8JsonWriter fields, AccessRequestDecisionRecord decision)
    {
        Text(fields, "outcome", EnumWireName.Of(decision.Outcome, AccessJsonContext.Default.AccessDecisionOutcome));
        Map(fields, "by", person => WritePerson(person, decision.By));
        Instant(fields, "at", decision.At);
        Text(fields, "comment", decision.Comment);
        Flag(fields, "notified", decision.Notified);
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
        Flag(fields, "revised", entry.Revised);
        if (entry.By is { } by) {
            Map(fields, "by", person => WritePerson(person, by));
        }

        if (entry.Notified is { } notified) {
            Flag(fields, "notified", notified);
        }

        if (entry.NotificationClaim is { } claim) {
            Text(fields, "notificationClaim", claim);
        }
    }

    /// <summary>Firestore sends and expects 64-bit integers as decimal strings.</summary>
    private static void Integer(Utf8JsonWriter writer, string name, long value)
    {
        writer.WriteStartObject(name);
        writer.WriteString("integerValue", value.ToString(CultureInfo.InvariantCulture));
        writer.WriteEndObject();
    }

    private static void Flag(Utf8JsonWriter writer, string name, bool value)
    {
        writer.WriteStartObject(name);
        writer.WriteBoolean("booleanValue", value);
        writer.WriteEndObject();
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
