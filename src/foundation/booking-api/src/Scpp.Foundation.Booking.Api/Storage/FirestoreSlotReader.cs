using System.Globalization;
using Scpp.Foundation.Booking.Api.Dayparts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>
/// Reads the <c>booking-slots</c> collection with one query: a range filter on <c>date</c>, which needs only the single-field
/// index Firestore creates itself. Firestore deletes a document once its <c>expiresAt</c> has passed, which can take a while,
/// so a slot that is past it counts as gone already.
/// </summary>
internal sealed class FirestoreSlotReader(FirestoreClient firestore, TimeProvider clock) : ISlotReader
{
    public async Task<IReadOnlyList<TakenDaypart>> TakenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var query = FirestoreQuery.StringRange(BookingCollections.Slots, "date",
            from.ToString(BookingDocumentWriter.DateFormat, CultureInfo.InvariantCulture),
            to.ToString(BookingDocumentWriter.DateFormat, CultureInfo.InvariantCulture));
        var documents = await firestore.QueryAsync(query, cancellationToken);
        return [.. documents
            .Select(SlotDocumentReader.Read)
            .Where(slot => slot.ExpiresAt > clock.GetUtcNow())
            .Select(slot => new TakenDaypart(slot.Date, slot.Daypart))
            .Distinct()
            .OrderBy(taken => taken.Date)
            .ThenBy(taken => DaypartCatalog.OrderOf(taken.Daypart))];
    }

    public async Task<IReadOnlyList<StoredSlot>> OnDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var text = day.ToString(BookingDocumentWriter.DateFormat, CultureInfo.InvariantCulture);
        var documents = await firestore.QueryAsync(FirestoreQuery.StringRange(BookingCollections.Slots, "date", text, text), cancellationToken);
        return [.. documents.Select(document => new StoredSlot(SlotDocumentReader.Read(document), document.UpdateTime))];
    }
}
