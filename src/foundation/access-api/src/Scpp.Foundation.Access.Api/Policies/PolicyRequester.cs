namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>What the rules look at outside the request: the requester's membership and earlier approvals.</summary>
internal sealed record PolicyRequester
{
    public required bool IsGroupMember { get; init; }

    public required int ApprovedThisMonth { get; init; }
}
