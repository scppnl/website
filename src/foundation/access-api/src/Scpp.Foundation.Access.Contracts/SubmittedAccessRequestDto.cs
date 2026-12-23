using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>
/// What the member who submits a request is answered. A manager may have decided by then, so it has no field for who decided,
/// what they wrote or what happened before: those are for managers only.
/// </summary>
public sealed class SubmittedAccessRequestDto
{
    public required string Id { get; init; }

    public required AccessRequestPersonDto Requester { get; init; }

    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }

    public required string Reason { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Category { get; init; }
    public required AccessRequestStatus Status { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset SubmittedAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SubmittedDecisionDto? Decision { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessLockAccessDto? LockAccess { get; init; }

    /// <summary>Opaque: compare, never parse.</summary>
    public required string Revision { get; init; }
}
