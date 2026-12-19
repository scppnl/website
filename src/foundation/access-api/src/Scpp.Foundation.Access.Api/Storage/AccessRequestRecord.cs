using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>
/// A request as it is stored. A new request is pending and has no decision; a manager's decision changes the status and
/// holds the latest decision.
/// </summary>
internal sealed record AccessRequestRecord
{
    /// <summary>The document id.</summary>
    public required string Id { get; init; }

    /// <summary>Who asked, from the sign-in session.</summary>
    public required AccessRequestPerson Requester { get; init; }

    /// <summary>The locks, without duplicates.</summary>
    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    /// <summary>When access starts (UTC).</summary>
    public required DateTimeOffset Start { get; init; }

    /// <summary>When access ends (UTC).</summary>
    public required DateTimeOffset End { get; init; }

    /// <summary>What access is needed for, trimmed.</summary>
    public required string Reason { get; init; }

    /// <summary>The stored category name, which can come from a newer API. Older requests may have none.</summary>
    public string? Category { get; init; }

    /// <summary>Pending until a manager decides.</summary>
    public AccessRequestStatus Status { get; init; } = AccessRequestStatus.Pending;

    /// <summary>The latest decision; null while the request is pending.</summary>
    public AccessRequestDecisionRecord? Decision { get; init; }

    /// <summary>The access set up in Bold; null until the request is approved for the first time.</summary>
    public AccessRequestLockAccessRecord? LockAccess { get; init; }

    /// <summary>When the API received the request (UTC).</summary>
    public required DateTimeOffset SubmittedAt { get; init; }

    /// <summary>When Firestore's time-to-live policy deletes the document.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>What happened to the request, oldest first.</summary>
    public required IReadOnlyList<AccessRequestHistoryRecord> History { get; init; }
}
