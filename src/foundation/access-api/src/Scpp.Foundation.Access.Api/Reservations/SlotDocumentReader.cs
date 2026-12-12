using System.Globalization;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>
/// Reads a slot document of the booking API, the shape its README documents as a contract (<c>booking-slots/{yyyy-MM-dd}-{daypart}</c>
/// with <c>bookingId</c>, <c>date</c>, <c>daypart</c>, <c>start</c>, <c>end</c> and <c>expiresAt</c>). A document of another shape is
/// not trusted and not skipped, because a skipped slot would let a request through for a time that is rented: it is reported as an
/// unusable answer.
/// </summary>
internal static class SlotDocumentReader
{
    internal const string DateFormat = "yyyy-MM-dd";

    /// <summary>The dayparts the venue has. The booking API refuses any other, and so does this reader.</summary>
    private static readonly string[] Dayparts = ["ochtend", "middag", "avond"];

    internal static BookingSlotDocument Read(FirestoreDocument document) => document.Read(slot => {
        var fields = slot.Fields;
        var bookingId = FirestoreFieldReader.Text(fields, "bookingId");
        var date = FirestoreFieldReader.Text(fields, "date");
        var daypart = FirestoreFieldReader.Text(fields, "daypart");
        var start = FirestoreFieldReader.Instant(fields, "start");
        var end = FirestoreFieldReader.Instant(fields, "end");
        var expiresAt = FirestoreFieldReader.Instant(fields, "expiresAt");

        // The id says which daypart the document holds, so one that disagrees with its own id is not trusted. Neither is one that
        // holds no time, or a daypart the venue does not have.
        _ = DateOnly.ParseExact(date, DateFormat, CultureInfo.InvariantCulture);
        if (bookingId.Length == 0 || !Dayparts.Contains(daypart, StringComparer.Ordinal) || slot.Id != $"{date}-{daypart}" || end <= start) {
            throw new FormatException("The slot does not have the documented shape.");
        }

        return new BookingSlotDocument(start, end, expiresAt);
    });
}
