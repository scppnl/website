using Scpp.Foundation.Booking.Api.Dayparts;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>It holds no personal data. Anything that reads or writes <c>booking-slots</c> follows the shape in the README.</summary>
internal sealed record BookingSlotRecord
{
    public required string BookingId { get; init; }

    public required DateOnly Date { get; init; }

    public required string Daypart { get; init; }

    public required DateTimeOffset Start { get; init; }

    public required DateTimeOffset End { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    internal string Id => SlotId.For(Date, Daypart);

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
