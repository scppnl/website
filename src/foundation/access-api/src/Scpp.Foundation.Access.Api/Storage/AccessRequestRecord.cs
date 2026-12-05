using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>
/// A newly received request as it is stored. A new request is always pending, so it has no decision yet.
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

    /// <summary>When the API received the request (UTC).</summary>
    public required DateTimeOffset SubmittedAt { get; init; }

    /// <summary>When Firestore's time-to-live policy deletes the document.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>What happened to the request, oldest first.</summary>
    public required IReadOnlyList<AccessRequestHistoryRecord> History { get; init; }
}
