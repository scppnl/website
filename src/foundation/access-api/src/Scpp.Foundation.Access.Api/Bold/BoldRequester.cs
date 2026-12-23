namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>What Bold says about a requester.</summary>
internal sealed record BoldRequester
{
    public required bool HasNoUser { get; init; }

    /// <summary>Set only when exactly one user has the address.</summary>
    public long? UserId { get; init; }
}
