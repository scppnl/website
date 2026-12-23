using System.Globalization;
using System.Text.Json;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Serialization;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>By hand because reflection-based serialization is not available in a Native AOT build. A document that does not have the shape this API writes is not trusted: it is reported as an unusable answer, not guessed at.</summary>
internal static class FirestoreAccessRequestReader
{
    internal static StoredAccessRequest Read(JsonElement document)
    {
        try {
            var fields = document.GetProperty("fields");
            var name = document.GetProperty("name").GetString()!;
            var request = new AccessRequestRecord
            {
                Id = name[(name.LastIndexOf('/') + 1)..],
                Requester = Person(MapFields(fields, "requester")),
                Locks = [.. Values(fields, "locks").Select(value => Enum(value.GetProperty("stringValue").GetString(), AccessJsonContext.Default.AccessLockId))],
                Start = Instant(fields, "start"),
                End = Instant(fields, "end"),
                Reason = Text(fields, "reason"),
                Category = ReadCategory(fields),
                Status = Enum(Text(fields, "status"), AccessJsonContext.Default.AccessRequestStatus),
                Decision = fields.TryGetProperty("decision", out var decision) ? Decision(decision.GetProperty("mapValue").GetProperty("fields")) : null,
                LockAccess = fields.TryGetProperty("lockAccess", out var access) ? LockAccess(access.GetProperty("mapValue").GetProperty("fields")) : null,
                SubmittedAt = Instant(fields, "submittedAt"),
                ExpiresAt = Instant(fields, "expiresAt"),
                History = [.. Values(fields, "history").Select(value => HistoryEntry(value.GetProperty("mapValue").GetProperty("fields")))],
            };
            return new(request, document.GetProperty("updateTime").GetString()!);
        } catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException) {
            throw new GoogleUnavailableException("invalid-response", exception);
        }
    }

    // A newer API can write categories this version cannot validate for new requests. Preserve them on read and update.
    private static string? ReadCategory(JsonElement fields) =>
        fields.TryGetProperty("category", out var category) && category.ValueKind == JsonValueKind.Object &&
        category.TryGetProperty("stringValue", out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static AccessRequestDecisionRecord Decision(JsonElement fields) => new()
    {
        Outcome = Enum(Text(fields, "outcome"), AccessJsonContext.Default.AccessDecisionOutcome),
        By = Person(MapFields(fields, "by")),
        At = Instant(fields, "at"),
        Comment = Text(fields, "comment"),
        Notified = Flag(fields, "notified"),
        Automatic = IsAutomatic(fields),
    };

    private static AccessRequestLockAccessRecord LockAccess(JsonElement fields) => new()
    {
        BoldUserId = Integer(fields, "boldUserId"),
        Locks = [.. Values(fields, "locks").Select(value => LockShare(value.GetProperty("mapValue").GetProperty("fields")))],
    };

    private static AccessRequestLockShareRecord LockShare(JsonElement fields) => new()
    {
        Lock = Enum(Text(fields, "lock"), AccessJsonContext.Default.AccessLockId),
        State = Enum(Text(fields, "state"), AccessJsonContext.Default.AccessLockShareState),
        ShareId = fields.TryGetProperty("shareId", out _) ? Integer(fields, "shareId") : null,
    };

    private static AccessRequestHistoryRecord HistoryEntry(JsonElement fields) => new()
    {
        Event = Enum(Text(fields, "event"), AccessJsonContext.Default.AccessHistoryEvent),
        At = Instant(fields, "at"),
        Revised = Flag(fields, "revised"),
        By = fields.TryGetProperty("by", out var by) ? Person(by.GetProperty("mapValue").GetProperty("fields")) : null,
        Notified = fields.TryGetProperty("notified", out var notified) ? notified.GetProperty("booleanValue").GetBoolean() : null,
        NotificationClaim = fields.TryGetProperty("notificationClaim", out var claim) ? claim.GetProperty("stringValue").GetString() : null,
        Automatic = IsAutomatic(fields),
    };

    // Written only when true, so older decisions have no such field.
    private static bool IsAutomatic(JsonElement fields) => fields.TryGetProperty("automatic", out _) && Flag(fields, "automatic");

    private static AccessRequestPerson Person(JsonElement fields) =>
        new(Text(fields, "email"), fields.GetProperty("name").TryGetProperty("stringValue", out var name) ? name.GetString() : null);

    private static TEnum Enum<TEnum>(string? name, System.Text.Json.Serialization.Metadata.JsonTypeInfo<TEnum> typeInfo)
        where TEnum : struct, Enum =>
        EnumWireName.TryParse(name, typeInfo, out var value) ? value : throw new FormatException("Unknown value.");

    private static string Text(JsonElement fields, string name) => fields.GetProperty(name).GetProperty("stringValue").GetString()!;

    private static long Integer(JsonElement fields, string name) =>
        long.Parse(fields.GetProperty(name).GetProperty("integerValue").GetString()!, NumberStyles.None, CultureInfo.InvariantCulture);

    private static bool Flag(JsonElement fields, string name) => fields.GetProperty(name).GetProperty("booleanValue").GetBoolean();

    private static DateTimeOffset Instant(JsonElement fields, string name) =>
        DateTimeOffset.Parse(fields.GetProperty(name).GetProperty("timestampValue").GetString()!, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private static JsonElement MapFields(JsonElement fields, string name) => fields.GetProperty(name).GetProperty("mapValue").GetProperty("fields");

    /// <summary>The elements of an array field; Firestore leaves <c>values</c> out of an empty array.</summary>
    private static IEnumerable<JsonElement> Values(JsonElement fields, string name) =>
        fields.GetProperty(name).GetProperty("arrayValue").TryGetProperty("values", out var values) ? values.EnumerateArray() : [];
}
