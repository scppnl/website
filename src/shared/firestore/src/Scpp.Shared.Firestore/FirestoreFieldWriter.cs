using System.Globalization;
using System.Text.Json;

namespace Scpp.Shared.Firestore;

/// <summary>Writes fields in Firestore's REST form, where every value is wrapped in its type (<c>stringValue</c>, <c>timestampValue</c>, ...).</summary>
public sealed class FirestoreFieldWriter
{
    private readonly Utf8JsonWriter writer;

    internal FirestoreFieldWriter(Utf8JsonWriter writer) => this.writer = writer;

    public void Text(string name, string value)
    {
        writer.WriteStartObject(name);
        writer.WriteString("stringValue", value);
        writer.WriteEndObject();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Maintainability", "AV1564:Parameter is of type bool",
        Justification = "A booleanValue field: the value is the field, there is no operation to choose.")]
    public void Flag(string name, bool value)
    {
        writer.WriteStartObject(name);
        writer.WriteBoolean("booleanValue", value);
        writer.WriteEndObject();
    }

    /// <summary>Firestore sends and expects 64-bit integers as decimal strings.</summary>
    public void Integer(string name, long value)
    {
        writer.WriteStartObject(name);
        writer.WriteString("integerValue", value.ToString(CultureInfo.InvariantCulture));
        writer.WriteEndObject();
    }

    /// <summary>A timestamp in UTC; Firestore keeps it as an instant.</summary>
    public void Instant(string name, DateTimeOffset value)
    {
        writer.WriteStartObject(name);
        writer.WriteString("timestampValue", value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture));
        writer.WriteEndObject();
    }

    /// <summary>A map field: <c>{ "name": { "mapValue": { "fields": ... } } }</c>.</summary>
    public void Map(string name, Action<FirestoreFieldWriter> fields)
    {
        writer.WriteStartObject(name);
        WriteMapValue(fields);
        writer.WriteEndObject();
    }

    /// <summary>An array of strings.</summary>
    public void TextArray(string name, IEnumerable<string> values) =>
        WriteArray(name, () => {
            foreach (var value in values) {
                writer.WriteStartObject();
                writer.WriteString("stringValue", value);
                writer.WriteEndObject();
            }
        });

    /// <summary>An array of maps, one per item.</summary>
    public void MapArray<T>(string name, IEnumerable<T> items, Action<FirestoreFieldWriter, T> fields) =>
        WriteArray(name, () => {
            foreach (var item in items) {
                writer.WriteStartObject();
                WriteMapValue(inner => fields(inner, item));
                writer.WriteEndObject();
            }
        });

    private void WriteMapValue(Action<FirestoreFieldWriter> fields)
    {
        writer.WriteStartObject("mapValue");
        writer.WriteStartObject("fields");
        fields(this);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private void WriteArray(string name, Action values)
    {
        writer.WriteStartObject(name);
        writer.WriteStartObject("arrayValue");
        writer.WriteStartArray("values");
        values();
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }
}
