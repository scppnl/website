using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>The end of an attempt to change a decision, with the request as it is now when it was applied.</summary>
internal sealed record AccessRequestDecisionResult(AccessRequestDecisionResultKind Kind, AccessRequestRecord? Request = null)
{
    internal static AccessRequestDecisionResult Of(AccessRequestDecisionResultKind kind) => new(kind);
}
