using Scpp.Foundation.Booking.Api.Dayparts;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>
/// A slot document: the claim on one daypart. It exists exactly while its booking is <c>approved</c> or <c>completed</c>, and
/// holds no personal data. Anything that reads or writes <c>booking-slots</c> follows the shape in the README.
/// </summary>
internal sealed record BookingSlotRecord
{
    /// <summary>The booking that holds the daypart.</summary>
    public required string BookingId { get; init; }

    public required DateOnly Date { get; init; }

    /// <summary><c>ochtend</c>, <c>middag</c> or <c>avond</c>.</summary>
    public required string Daypart { get; init; }

    /// <summary>When the daypart starts (UTC), read at the venue.</summary>
    public required DateTimeOffset Start { get; init; }

    /// <summary>When the daypart ends (UTC), read at the venue.</summary>
    public required DateTimeOffset End { get; init; }

    /// <summary>The booking's <c>expiresAt</c>.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>The document id.</summary>
    internal string Id => SlotId.For(Date, Daypart);

    /// <summary>The slots a booking holds while it is approved or completed, one per daypart, in day order.</summary>
    internal static IReadOnlyList<BookingSlotRecord> For(BookingRecord booking) =>
    [
        .. booking.Dayparts
            .Select(name => DaypartCatalog.Find(name) ?? throw new ArgumentException("Unknown daypart."))
            .Select(part => new BookingSlotRecord
            {
                BookingId = booking.Id,
                Date = booking.Date,
                Daypart = part.Name,
                Start = part.StartOn(booking.Date),
                End = part.EndOn(booking.Date),
                ExpiresAt = booking.ExpiresAt,
            }),
    ];
}
