using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>
/// The collection of access requests. Submitting is open to every signed-in user; reading is for managers.
/// The result types are the final contract; the bodies answer <c>501</c> until the logic is written.
/// </summary>
[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The parameters are the final contract; the logic that uses them is not written yet.")]
[SuppressMessage("Major Code Smell", "S1172:Unused method parameters should be removed", Justification = "The parameters are the final contract; the logic that uses them is not written yet.")]
internal static class AccessRequestsEndpoint
{
    /// <summary><c>POST /access-requests</c>: 201 with <c>Location</c> and the request, or 400 for invalid input.</summary>
    internal static Task<Results<Created<AccessRequestDto>, ValidationProblem, ProblemHttpResult>> PostAsync(
        SubmitAccessRequestDto request, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        Task.FromResult<Results<Created<AccessRequestDto>, ValidationProblem, ProblemHttpResult>>(NotImplementedResult.Create());

    /// <summary><c>GET /access-requests?status=</c>: 200 with the requests, optionally of one status, or 400 for an unknown status.</summary>
    internal static Task<Results<Ok<AccessRequestDto[]>, ValidationProblem, ProblemHttpResult>> ListAsync(
        string? status, CancellationToken cancellationToken) =>
        Task.FromResult<Results<Ok<AccessRequestDto[]>, ValidationProblem, ProblemHttpResult>>(NotImplementedResult.Create());

    /// <summary><c>GET /access-requests/{id}</c>: 200 with the request, or 404.</summary>
    internal static Task<Results<Ok<AccessRequestDto>, NotFound, ProblemHttpResult>> GetAsync(
        string id, CancellationToken cancellationToken) =>
        Task.FromResult<Results<Ok<AccessRequestDto>, NotFound, ProblemHttpResult>>(NotImplementedResult.Create());
}
