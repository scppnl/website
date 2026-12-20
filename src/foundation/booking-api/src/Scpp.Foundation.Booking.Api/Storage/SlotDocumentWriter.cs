using System.Globalization;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Storage;

internal static class SlotDocumentWriter
{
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
