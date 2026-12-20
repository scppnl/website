namespace Scpp.Foundation.Access.Api.Storage;

internal sealed record AccessRequestLockAccessRecord
{
    public required long BoldUserId { get; init; }

    public required IReadOnlyList<AccessRequestLockShareRecord> Locks { get; init; }
}
