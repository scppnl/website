using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

public sealed class BookingDto
{
    public required string Id { get; init; }

    public required BookingStatus Status { get; init; }

    public required BookingSource Source { get; init; }

    public required BookingRenterDto Renter { get; init; }

    public required string Building { get; init; }

    public required string GroupType { get; init; }

    public required DateOnly Date { get; init; }

    public required IReadOnlyList<string> Dayparts { get; init; }

    public required int Guests { get; init; }

    public required string Remarks { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset SubmittedAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BookingStatusChangeDto? StatusChange { get; init; }

    public required IReadOnlyList<BookingHistoryEntryDto> History { get; init; }

    /// <summary>It is a warning only: nothing was changed, and a manager decides what to do.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<AccessConflictDto>? AccessConflicts { get; init; }

    /// <summary>A failed check is never an answer of "no conflicts".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AccessConflictsUnavailable { get; init; }

    /// <summary>Opaque: compare, never parse.</summary>
    public required string Revision { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BookingWebKeyDto? WebKey { get; init; }
}
