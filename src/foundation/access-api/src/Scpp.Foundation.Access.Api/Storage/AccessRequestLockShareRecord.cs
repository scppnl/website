using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>The smart-lock access of one lock of a stored request.</summary>
internal sealed record AccessRequestLockShareRecord
{
    public required AccessLockId Lock { get; init; }
    public required AccessLockShareState State { get; init; }

    /// <summary>Bold's id of the share while access is in place, or of one that could not be removed yet.</summary>
    public long? ShareId { get; init; }
}
