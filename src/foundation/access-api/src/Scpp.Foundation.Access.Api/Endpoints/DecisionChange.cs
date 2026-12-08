using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>A change to a request's decision, and whether it needs the requester's Bold user.</summary>
internal sealed record DecisionChange
{
    /// <summary>Applies the change to the request as read. Returns null when there is nothing to change (a withdrawal without a decision).</summary>
    public required Func<AccessRequestRecord, AccessRequestPerson, AccessRequestChange?> Apply { get; init; }

    /// <summary>True for an approval: the requester must be a Bold user (found by e-mail address, never created).</summary>
    public bool NeedsBoldUser { get; init; }
}
