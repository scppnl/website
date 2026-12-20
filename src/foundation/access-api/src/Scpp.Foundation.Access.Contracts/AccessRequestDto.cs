using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

public sealed class AccessRequestDto
{
    public required string Id { get; init; }

    public required AccessRequestPersonDto Requester { get; init; }

    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }

    public required string Reason { get; init; }

    /// <summary>The stored category name. Readers may encounter a name added by a newer API.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Category { get; init; }
    public required AccessRequestStatus Status { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset SubmittedAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessDecisionRecordDto? Decision { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessLockAccessDto? LockAccess { get; init; }

    public required IReadOnlyList<AccessRequestHistoryEntryDto> History { get; init; }

    /// <summary>A warning for the managers: the request was made or approved before the reservation, and nothing was changed. It says nothing about who rents, only which reservations make up each period (their ids, to open them).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ReservedPeriodDto>? ReservedPeriods { get; init; }

    /// <summary>A failed check is never an answer of "no conflicts".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReservedPeriodsUnavailable { get; init; }

    /// <summary>Opaque: compare, never parse.</summary>
    public required string Revision { get; init; }
}
