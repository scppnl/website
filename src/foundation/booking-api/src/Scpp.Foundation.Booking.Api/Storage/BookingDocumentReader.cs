using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>
/// Reads a Firestore document back into a booking, the counterpart of <see cref="BookingDocumentWriter"/>. A document that does
/// not have the shape this API writes is not trusted: <see cref="FirestoreDocument.Read{T}"/> reports it as an unusable answer.
/// </summary>
internal static class BookingDocumentReader
{
    internal static StoredBooking Read(FirestoreDocument document) => document.Read(Booking);

    private static StoredBooking Booking(FirestoreDocument document)
    {
        var fields = document.Fields;
        var booking = new BookingRecord
        {
            Id = FirestoreFieldReader.Text(fields, "id"),
            WebKey = ReadWebKey(fields),
            Status = Enum(FirestoreFieldReader.Text(fields, "status"), BookingJsonContext.Default.BookingStatus),
            Source = Enum(FirestoreFieldReader.Text(fields, "source"), BookingJsonContext.Default.BookingSource),
            Renter = Renter(FirestoreFieldReader.Map(fields, "renter")),
            Building = FirestoreFieldReader.Text(fields, "building"),
            GroupType = FirestoreFieldReader.Text(fields, "groupType"),
            Date = DateOnly.ParseExact(FirestoreFieldReader.Text(fields, "date"), BookingDocumentWriter.DateFormat, CultureInfo.InvariantCulture),
            Dayparts = FirestoreFieldReader.TextArray(fields, "dayparts"),
            Guests = checked((int)FirestoreFieldReader.Integer(fields, "guests")),
            Remarks = FirestoreFieldReader.Text(fields, "remarks"),
            SubmittedAt = FirestoreFieldReader.Instant(fields, "submittedAt"),
            History = [.. FirestoreFieldReader.MapArray(fields, "history").Select(HistoryEntry)],
            TeamNotified = FirestoreFieldReader.Flag(fields, "teamNotified"),
            NotificationClaimedAt = fields.TryGetProperty(BookingNotification.ClaimField, out _) ? FirestoreFieldReader.Instant(fields, BookingNotification.ClaimField) : null,
            ExpiresAt = FirestoreFieldReader.Instant(fields, "expiresAt"),
        };
        return new(booking, document.UpdateTime);
    }

    private static WebKeys.WebKeyRecord? ReadWebKey(JsonElement fields)
    {
        if (OptionalText(fields, "webKey") is not { } value) {
            return null;
        }

        try {
            return JsonSerializer.Deserialize(value, BookingJsonContext.Default.WebKeyRecord)
                ?? throw new FormatException("Invalid WebKey state.");
        } catch (JsonException) {
            throw new FormatException("Invalid WebKey state.");
        }
    }

    private static BookingRenter Renter(JsonElement fields) => new(
        FirestoreFieldReader.Text(fields, "name"), FirestoreFieldReader.Text(fields, "organisation"),
        FirestoreFieldReader.Text(fields, "email"), FirestoreFieldReader.Text(fields, "phone"));

    private static BookingHistoryRecord HistoryEntry(JsonElement fields) => new(
        Enum(FirestoreFieldReader.Text(fields, "event"), BookingJsonContext.Default.BookingHistoryEvent),
        FirestoreFieldReader.Instant(fields, "at"))
    {
        By = OptionalText(fields, "by"),
        From = OptionalValue(fields, "from", (map, name) => Enum(FirestoreFieldReader.Text(map, name), BookingJsonContext.Default.BookingStatus)),
        To = OptionalValue(fields, "to", (map, name) => Enum(FirestoreFieldReader.Text(map, name), BookingJsonContext.Default.BookingStatus)),
        Comment = OptionalText(fields, "comment"),
        Notified = OptionalValue(fields, "notified", FirestoreFieldReader.Flag),
    };

    /// <summary>A text field of an entry that only some entries have; null when it is absent, and an error when it is there with another type.</summary>
    private static string? OptionalText(JsonElement fields, string name) =>
        fields.TryGetProperty(name, out _) ? FirestoreFieldReader.Text(fields, name) : null;

    /// <summary>
    /// A value field of an entry that only some entries have; null when it is absent, never the default of the type: a missing
    /// <c>notified</c> is not <c>false</c> (a mail that failed), and a missing status is not the first one.
    /// </summary>
    private static T? OptionalValue<T>(JsonElement fields, string name, Func<JsonElement, string, T> read)
        where T : struct =>
        fields.TryGetProperty(name, out _) ? read(fields, name) : null;

    private static TEnum Enum<TEnum>(string name, JsonTypeInfo<TEnum> typeInfo)
        where TEnum : struct, Enum =>
        EnumWireName.TryParse(name, typeInfo, out var value) ? value : throw new FormatException("Unknown value.");
}
