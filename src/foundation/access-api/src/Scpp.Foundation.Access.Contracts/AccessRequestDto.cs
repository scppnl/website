using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>An access request, as returned to the member who made it and to managers.</summary>
public sealed class AccessRequestDto
{
    /// <summary>Opaque identifier of the request.</summary>
    public required string Id { get; init; }

    /// <summary>Who asked, from the sign-in session.</summary>
    public required AccessRequestPersonDto Requester { get; init; }

    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }

    public required string Reason { get; init; }

    /// <summary>The selected category, absent for requests submitted before categories were introduced.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessRequestCategory? Category { get; init; }
    public required AccessRequestStatus Status { get; init; }

    /// <summary>Set by the API when the request is received.</summary>
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset SubmittedAt { get; init; }

    /// <summary>The latest decision; missing while the request is pending.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessDecisionRecordDto? Decision { get; init; }

    /// <summary>
    /// The smart-lock access set up for the request; missing until the request has been approved at least once. After a
    /// decision, a lock in <c>failed</c> state means Bold is not in line with the request yet.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessLockAccessDto? LockAccess { get; init; }

    public required IReadOnlyList<AccessRequestHistoryEntryDto> History { get; init; }

    /// <summary>
    /// The times in which the clubhouse is rented that overlap this request (the rented hours plus an hour on each side, merged), as
    /// a warning for the managers: the request was made or approved before the reservation, and nothing was changed. Only a pending or
    /// approved request that has not ended has any, and the property is missing when there are none. It says nothing about who rents, only which reservations make up each period (their ids, to open them).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ReservedPeriodDto>? ReservedPeriods { get; init; }

    /// <summary>
    /// True when the reservations could not be read, so <see cref="ReservedPeriods"/> says nothing: a failed check is never an answer
    /// of "no conflicts". Missing otherwise, and only for a pending or approved request that has not ended.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReservedPeriodsUnavailable { get; init; }

    /// <summary>
    /// The version of the request this answer shows. <c>PUT</c> and <c>DELETE</c> on <c>/access/requests/{id}/decision</c> must
    /// send it back in <c>If-Match</c> (quoted), and are refused with 412 when the request has changed since. Opaque: compare, never parse.
    /// </summary>
    public required string Revision { get; init; }
}
