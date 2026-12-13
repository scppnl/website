using System.Globalization;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Writes a slot as a Firestore document, the shape the README documents as a contract.</summary>
internal static class SlotDocumentWriter
{
    /// <summary>Every field of a slot, which a write over an old slot names.</summary>
    internal static readonly string[] Fields = ["bookingId", "date", "daypart", "start", "end", "expiresAt"];

    internal static HttpContent ToContent(BookingSlotRecord slot) => FirestoreContent.Fields(fields => {
        fields.Text("bookingId", slot.BookingId);
        fields.Text("date", slot.Date.ToString(BookingDocumentWriter.DateFormat, CultureInfo.InvariantCulture));
        fields.Text("daypart", slot.Daypart);
        fields.Instant("start", slot.Start);
        fields.Instant("end", slot.End);
        fields.Instant("expiresAt", slot.ExpiresAt);
    });
}
