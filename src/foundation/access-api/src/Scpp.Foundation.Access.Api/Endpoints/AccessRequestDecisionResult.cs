using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>The end of an attempt to change a decision, with the request as it is now (and its new version) when it was applied.</summary>
internal sealed record AccessRequestDecisionResult(AccessRequestDecisionResultKind Kind, StoredAccessRequest? Stored = null)
{
    internal static AccessRequestDecisionResult Of(AccessRequestDecisionResultKind kind) => new(kind);
}
