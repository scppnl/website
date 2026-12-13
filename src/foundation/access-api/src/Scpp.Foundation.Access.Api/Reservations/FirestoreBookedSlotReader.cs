using System.Globalization;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>
/// Reads the booking API's <c>booking-slots</c> collection, and nothing else: never the reservations themselves. One query with a range
/// on the document id, which starts with the date and needs no index, widened by a day on each side so that the hour of margin at
/// midnight is caught. A document is selected by its id alone, so one that lacks a field is read and refused, never left out. Firestore deletes a document some time after its <c>expiresAt</c>, so a slot that is past it counts as
/// gone already.
/// </summary>
internal sealed class FirestoreBookedSlotReader(FirestoreClient firestore, FirestoreSettings settings, TimeProvider clock) : IBookedSlotReader
{
    internal const string Collection = "booking-slots";

    public async Task<IReadOnlyList<BookedSlot>> ReadAsync(DateTimeOffset from, DateTimeOffset to, FirestoreTransaction? transaction, CancellationToken cancellationToken)
    {
        // An id is "{yyyy-MM-dd}-{daypart}", so every id of a day sorts before the id of the day after it.
        var query = FirestoreQuery.IdRange(settings, Collection, Format(Day(from).AddDays(-1)), Format(Day(to).AddDays(2)));
        try {
            var documents = await firestore.QueryAsync(query, transaction, cancellationToken);
            var now = clock.GetUtcNow();
            return [.. documents
                .Select(SlotDocumentReader.Read)
                .Where(slot => slot.ExpiresAt > now && slot.Start < to && from < slot.End)
                .Select(slot => new BookedSlot(slot.Start, slot.End, slot.BookingId))];
        } catch (FirestoreException exception) {
            throw new GoogleUnavailableException(exception.Category, exception);
        }
    }

    /// <summary>The day at the venue, where the slot documents' dates are.</summary>
    private static DateOnly Day(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, VenueTime.Zone).DateTime);

    private static string Format(DateOnly day) => day.ToString(SlotDocumentReader.DateFormat, CultureInfo.InvariantCulture);
}
