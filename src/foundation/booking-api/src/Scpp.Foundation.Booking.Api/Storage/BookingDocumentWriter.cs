using System.Globalization;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Writes a booking as a Firestore document. The shape is documented in the README and read back by <see cref="BookingDocumentReader"/>.</summary>
internal static class BookingDocumentWriter
{
    internal const string DateFormat = "yyyy-MM-dd";

    /// <summary>The names of the fields <see cref="NotifiedContent"/> writes, which is what the update of the notice names.</summary>
    internal static readonly string[] NotifiedFields = ["teamNotified"];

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
        fields.Instant("expiresAt", booking.ExpiresAt);
    });

    /// <summary>Only <c>teamNotified</c>, true: the rental team's mail was accepted.</summary>
    internal static HttpContent NotifiedContent() => FirestoreContent.Fields(fields => fields.Flag("teamNotified", true));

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
    }
}
