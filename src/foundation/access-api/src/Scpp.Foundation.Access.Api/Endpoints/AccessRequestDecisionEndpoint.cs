using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>
/// The decision on one access request, a sub-resource that exists once a manager has decided. Managers only.
/// The result types are the final contract; the bodies answer <c>501</c> until the logic is written.
/// </summary>
[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The parameters are the final contract; the logic that uses them is not written yet.")]
[SuppressMessage("Major Code Smell", "S1172:Unused method parameters should be removed", Justification = "The parameters are the final contract; the logic that uses them is not written yet.")]
internal static class AccessRequestDecisionEndpoint
{
    /// <summary>
    /// <c>PUT /access-requests/{id}/decision</c>: sets or replaces the decision. Idempotent. 200 with the updated
    /// request, 400 for invalid input, or 404.
    /// </summary>
    internal static Task<Results<Ok<AccessRequestDto>, ValidationProblem, NotFound, ProblemHttpResult>> PutAsync(
        string id, AccessRequestDecisionDto decision, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        Task.FromResult<Results<Ok<AccessRequestDto>, ValidationProblem, NotFound, ProblemHttpResult>>(NotImplementedResult.Create());

    /// <summary>
    /// <c>DELETE /access-requests/{id}/decision</c>: withdraws the decision, so the request is pending again. 204, or 404
    /// when the request does not exist or has no decision.
    /// </summary>
    internal static Task<Results<NoContent, NotFound, ProblemHttpResult>> DeleteAsync(
        string id, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        Task.FromResult<Results<NoContent, NotFound, ProblemHttpResult>>(NotImplementedResult.Create());
}
