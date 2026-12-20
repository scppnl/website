using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Endpoints;

internal sealed record AccessRequestDecisionResult(AccessRequestDecisionResultKind Kind, StoredAccessRequest? Stored = null)
{
    internal static AccessRequestDecisionResult Of(AccessRequestDecisionResultKind kind) => new(kind);
}
