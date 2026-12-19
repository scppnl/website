using System.Globalization;
using System.Text.Json;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Writes a booking as a Firestore document. The shape is documented in the README and read back by <see cref="BookingDocumentReader"/>.</summary>
internal static class BookingDocumentWriter
{
    internal const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// The names of the fields <see cref="NotifiedContent"/> writes, which is what the update of the notice names. The claim is
    /// named without a value, so it is removed.
    /// </summary>
    internal static readonly string[] NotifiedFields = ["teamNotified", BookingNotification.ClaimField];

    /// <summary>The field a claim writes.</summary>
    internal static readonly string[] ClaimFields = [BookingNotification.ClaimField];

    /// <summary>What a manager's change writes: everything except the id, the source, the submission time and the mail to the rental team.</summary>
    internal static readonly string[] ManagementFields =
        ["status", "renter", "building", "groupType", "date", "dayparts", "guests", "remarks", "history", "expiresAt", "webKey"];

    /// <summary>The field that records what happened to the booking.</summary>
    internal static readonly string[] HistoryFields = ["history"];

    /// <summary>The values of <see cref="ManagementFields"/>.</summary>
    internal static HttpContent ManagementContent(BookingRecord booking) => FirestoreContent.Fields(fields => {
        fields.Text("status", EnumWireName.Of(booking.Status, BookingJsonContext.Default.BookingStatus));
        fields.Map("renter", renter => WriteRenter(renter, booking.Renter));
        fields.Text("building", booking.Building);
        fields.Text("groupType", booking.GroupType);
        fields.Text("date", booking.Date.ToString(DateFormat, CultureInfo.InvariantCulture));
        fields.TextArray("dayparts", booking.Dayparts);
        fields.Integer("guests", booking.Guests);
        fields.Text("remarks", booking.Remarks);
        fields.MapArray("history", booking.History, WriteHistoryEntry);
        fields.Instant("expiresAt", booking.ExpiresAt);
        if (booking.WebKey is { } webKey) {
            fields.Text("webKey", JsonSerializer.Serialize(webKey, BookingJsonContext.Default.WebKeyRecord));
        }
    });

    /// <summary>The history only.</summary>
    internal static HttpContent HistoryContent(IReadOnlyList<BookingHistoryRecord> history) =>
        FirestoreContent.Fields(fields => fields.MapArray("history", history, WriteHistoryEntry));

    /// <summary>Every field, for a new booking.</summary>
    internal static HttpContent ToContent(BookingRecord booking) => FirestoreContent.Fields(fields => {
        fields.Text("id", booking.Id);
        fields.Text("status", EnumWireName.Of(booking.Status, BookingJsonContext.Default.BookingStatus));
        fields.Text("source", EnumWireName.Of(booking.Source, BookingJsonContext.Default.BookingSource));
        fields.Map("renter", renter => WriteRenter(renter, booking.Renter));
        fields.Text("building", booking.Building);
        fields.Text("groupType", booking.GroupType);
        fields.Text("date", booking.Date.ToString(DateFormat, CultureInfo.InvariantCulture));
        fields.TextArray("dayparts", booking.Dayparts);
        fields.Integer("guests", booking.Guests);
        fields.Text("remarks", booking.Remarks);
        fields.Instant("submittedAt", booking.SubmittedAt);
        fields.MapArray("history", booking.History, WriteHistoryEntry);
        fields.Flag("teamNotified", booking.TeamNotified);
        WriteClaim(fields, booking.NotificationClaimedAt);
        fields.Instant("expiresAt", booking.ExpiresAt);
    });

    /// <summary>Only the claim: when the request that is going to send the mail took it.</summary>
    internal static HttpContent ClaimContent(DateTimeOffset claimedAt) =>
        FirestoreContent.Fields(fields => fields.Instant(BookingNotification.ClaimField, claimedAt));

    /// <summary>No fields: an update that names the claim and writes nothing removes it.</summary>
    internal static HttpContent ReleaseContent() => FirestoreContent.Fields(_ => { });

    /// <summary><c>teamNotified</c> true, and no claim: the rental team's mail was accepted.</summary>
    internal static HttpContent NotifiedContent() => FirestoreContent.Fields(fields => fields.Flag("teamNotified", true));

    /// <summary>The claim on the mail, only while somebody holds it.</summary>
    private static void WriteClaim(FirestoreFieldWriter fields, DateTimeOffset? claimedAt)
    {
        if (claimedAt is { } claimed) {
            fields.Instant(BookingNotification.ClaimField, claimed);
        }
    }

    private static void WriteRenter(FirestoreFieldWriter fields, BookingRenter renter)
    {
        fields.Text("name", renter.Name);
        fields.Text("organisation", renter.Organisation);
        fields.Text("email", renter.Email);
        fields.Text("phone", renter.Phone);
    }

    private static void WriteHistoryEntry(FirestoreFieldWriter fields, BookingHistoryRecord entry)
    {
        fields.Text("event", EnumWireName.Of(entry.Event, BookingJsonContext.Default.BookingHistoryEvent));
        fields.Instant("at", entry.At);
        if (entry.By is { } by) {
            fields.Text("by", by);
        }

        if (entry.From is { } from) {
            fields.Text("from", EnumWireName.Of(from, BookingJsonContext.Default.BookingStatus));
        }

        if (entry.To is { } to) {
            fields.Text("to", EnumWireName.Of(to, BookingJsonContext.Default.BookingStatus));
        }

        if (entry.Comment is { } comment) {
            fields.Text("comment", comment);
        }

        if (entry.Notified is { } notified) {
            fields.Flag("notified", notified);
        }
    }
}
