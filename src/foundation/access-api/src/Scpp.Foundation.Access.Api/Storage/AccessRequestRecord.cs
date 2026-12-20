using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

internal sealed record AccessRequestRecord
{
    public required string Id { get; init; }

    public required AccessRequestPerson Requester { get; init; }

    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    public required DateTimeOffset Start { get; init; }

    public required DateTimeOffset End { get; init; }

    public required string Reason { get; init; }

    /// <summary>The stored category name, which can come from a newer API. Older requests may have none.</summary>
    public string? Category { get; init; }

    public AccessRequestStatus Status { get; init; } = AccessRequestStatus.Pending;

    public AccessRequestDecisionRecord? Decision { get; init; }

    public AccessRequestLockAccessRecord? LockAccess { get; init; }

    public required DateTimeOffset SubmittedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public required IReadOnlyList<AccessRequestHistoryRecord> History { get; init; }
}
