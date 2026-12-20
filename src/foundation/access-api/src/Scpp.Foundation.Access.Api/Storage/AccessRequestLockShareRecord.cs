using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

internal sealed record AccessRequestLockShareRecord
{
    public required AccessLockId Lock { get; init; }
    public required AccessLockShareState State { get; init; }

    public long? ShareId { get; init; }
}
