namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>What the API has set up in Bold for a request: the member's Bold user and the access of each lock.</summary>
internal sealed record AccessRequestLockAccessRecord
{
    /// <summary>The Bold user the shares are made for, found by the requester's e-mail address. Users are never created.</summary>
    public required long BoldUserId { get; init; }

    public required IReadOnlyList<AccessRequestLockShareRecord> Locks { get; init; }
}
