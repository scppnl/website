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
    /// The pending and approved access requests whose period overlaps a time in which the reservation keeps members out (its
    /// dayparts plus an hour on each side). Only an approved or completed reservation has any, and the property is missing when there
    /// are none. It is a warning only: nothing was changed, and a manager decides what to do.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<AccessConflictDto>? AccessConflicts { get; init; }

    /// <summary>
    /// True when the access requests could not be read, so <see cref="AccessConflicts"/> says nothing: a failed check is never an
    /// answer of "no conflicts". Missing otherwise, and only for an approved or completed reservation.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AccessConflictsUnavailable { get; init; }

    /// <summary>
    /// The version of the booking this answer shows. Every change must send it back in <c>If-Match</c> (quoted), and is refused
    /// with 412 when the booking has changed since. Opaque: compare, never parse.
    /// </summary>
    public required string Revision { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BookingWebKeyDto? WebKey { get; init; }
}
