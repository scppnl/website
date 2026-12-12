using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>A booking, as a manager sees it.</summary>
public sealed class BookingDto
{
    /// <summary>Opaque identifier of the booking.</summary>
    public required string Id { get; init; }

    public required BookingStatus Status { get; init; }

    public required BookingSource Source { get; init; }

    public required BookingRenterDto Renter { get; init; }

    /// <summary><c>groot</c>, <c>klein</c>, <c>beide</c> or <c>terrein</c>.</summary>
    public required string Building { get; init; }

    /// <summary><c>family</c>, <c>school</c>, <c>business</c> or <c>other</c>.</summary>
    public required string GroupType { get; init; }

    /// <summary>The rental day, <c>yyyy-MM-dd</c> at the venue.</summary>
    public required DateOnly Date { get; init; }

    /// <summary>The rented dayparts (<c>ochtend</c>, <c>middag</c>, <c>avond</c>), in day order.</summary>
    public required IReadOnlyList<string> Dayparts { get; init; }

    public required int Guests { get; init; }

    public required string Remarks { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset SubmittedAt { get; init; }

    /// <summary>The latest status change or undo; missing until a manager has changed the status.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BookingStatusChangeDto? StatusChange { get; init; }

    public required IReadOnlyList<BookingHistoryEntryDto> History { get; init; }

    /// <summary>
    /// The version of the booking this answer shows. Every change must send it back in <c>If-Match</c> (quoted), and is refused
    /// with 412 when the booking has changed since. Opaque: compare, never parse.
    /// </summary>
    public required string Revision { get; init; }
}
