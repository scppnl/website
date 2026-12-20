using System.Globalization;
using System.Text.Json;

namespace Scpp.Shared.Firestore;

public static class FirestoreFieldReader
{
    public static string Text(JsonElement fields, string name) => fields.GetProperty(name).GetProperty("stringValue").GetString()!;

    public static bool Flag(JsonElement fields, string name) => fields.GetProperty(name).GetProperty("booleanValue").GetBoolean();

    public static long Integer(JsonElement fields, string name) =>
        long.Parse(fields.GetProperty(name).GetProperty("integerValue").GetString()!, NumberStyles.None, CultureInfo.InvariantCulture);

    public static DateTimeOffset Instant(JsonElement fields, string name) =>
        DateTimeOffset.Parse(fields.GetProperty(name).GetProperty("timestampValue").GetString()!, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    public static JsonElement Map(JsonElement fields, string name) => fields.GetProperty(name).GetProperty("mapValue").GetProperty("fields");

    /// <summary>The strings of an array field; Firestore leaves <c>values</c> out of an empty array.</summary>
    public static IReadOnlyList<string> TextArray(JsonElement fields, string name) =>
        [.. Values(fields, name).Select(value => value.GetProperty("stringValue").GetString()!)];

    public static IReadOnlyList<JsonElement> MapArray(JsonElement fields, string name) =>
        [.. Values(fields, name).Select(value => value.GetProperty("mapValue").GetProperty("fields"))];

    private static IEnumerable<JsonElement> Values(JsonElement fields, string name) =>
        fields.GetProperty(name).GetProperty("arrayValue").TryGetProperty("values", out var values) ? values.EnumerateArray() : [];
}
