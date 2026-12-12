using System.Globalization;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Reads a slot document, the counterpart of <see cref="SlotDocumentWriter"/>. Another shape is reported as an unusable answer.</summary>
internal static class SlotDocumentReader
{
    internal static BookingSlotRecord Read(FirestoreDocument document) => document.Read(slot => {
        var fields = slot.Fields;
        var record = new BookingSlotRecord
        {
            BookingId = FirestoreFieldReader.Text(fields, "bookingId"),
            Date = DateOnly.ParseExact(FirestoreFieldReader.Text(fields, "date"), BookingDocumentWriter.DateFormat, CultureInfo.InvariantCulture),
            Daypart = FirestoreFieldReader.Text(fields, "daypart"),
            Start = FirestoreFieldReader.Instant(fields, "start"),
            End = FirestoreFieldReader.Instant(fields, "end"),
            ExpiresAt = FirestoreFieldReader.Instant(fields, "expiresAt"),
        };
        // The id says which daypart the document holds; a document that disagrees with its own id is not trusted.
        return record.Id == slot.Id ? record : throw new FormatException("The slot does not match its id.");
    });
}
