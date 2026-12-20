using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>The default converter would also accept a time without an offset and read it in the server's zone, which would silently move a request by an hour or two.</summary>
public sealed class UtcInstantConverter : JsonConverter<DateTimeOffset>
{
    private static readonly string[] Formats =
    [
        "yyyy-MM-dd'T'HH:mmK",
        "yyyy-MM-dd'T'HH:mm:ssK",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
    ];

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && HasOffset(reader.GetString()) &&
            DateTimeOffset.TryParseExact(reader.GetString(), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instant)) {
            return instant;
        }

        throw new JsonException("Expected a timestamp with an offset, such as 2026-12-28T16:00:00Z.");
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture));

    /// <summary>The offset is <c>Z</c> or <c>+hh:mm</c> / <c>-hh:mm</c>; the parser alone would also take a time without one.</summary>
    private static bool HasOffset(string? text) =>
        text is { Length: > 16 } && (text[^1] == 'Z' || text[^6] is '+' or '-' && text[^3] == ':');
}
