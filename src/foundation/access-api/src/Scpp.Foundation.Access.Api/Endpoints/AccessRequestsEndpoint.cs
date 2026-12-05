using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.Validation;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>
/// The collection of access requests. Submitting is open to every signed-in user; reading is for managers. Submitting is
/// written; the reads answer <c>501</c> until their logic is.
/// </summary>
internal sealed class AccessRequestsEndpoint(
    AccessRequestValidator validator, IAccessRequestStore store, TimeProvider clock, ILogger<AccessRequestsEndpoint> logger)
{
    /// <summary>
    /// <c>POST /access-requests</c>: 201 with <c>Location</c> and the request, 400 for invalid input, 403 when the session has no
    /// e-mail address, or 503 when the request could not be stored. The requester is the signed-in user, never the body.
    /// </summary>
    internal async Task<Results<Created<AccessRequestDto>, ValidationProblem, ProblemHttpResult>> PostAsync(
        SubmitAccessRequestDto request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (user.FindFirstValue("email") is not { Length: > 0 } email) {
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The session has no e-mail address");
        }

        var errors = validator.Validate(request);
        if (errors.Count > 0) {
            return TypedResults.ValidationProblem(errors.ToDictionary(error => error.Key, error => error.Value));
        }

        // Seconds are plenty, and the stored and returned values then agree to the digit.
        var submittedAt = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds());
        var end = request.End.ToUniversalTime();
        var stored = new AccessRequestRecord
        {
            Id = AccessRequestId.New(),
            Requester = new AccessRequestPerson(email.ToLowerInvariant(), user.FindFirstValue("name") is { Length: > 0 } name ? name : null),
            Locks = request.Locks,
            Start = request.Start.ToUniversalTime(),
            End = end,
            Reason = request.Reason.Trim(),
            SubmittedAt = submittedAt,
            ExpiresAt = AccessRequestRetention.ExpiresAt(end),
            History = [new AccessRequestHistoryRecord { Event = AccessHistoryEvent.Submitted, At = submittedAt }],
        };

        try {
            stored = await store.CreateAsync(stored, cancellationToken);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access request could not be stored: {FailureCategory}", exception.Category);
            return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The request could not be saved");
        }

        logger.LogInformation("Access request {AccessRequestId} submitted for {LockCount} locks", stored.Id, stored.Locks.Count);
        return TypedResults.Created($"/access-requests/{stored.Id}", stored.ToDto());
    }

    /// <summary><c>GET /access-requests?status=</c>: 200 with the requests, optionally of one status, or 400 for an unknown status. Not written yet.</summary>
    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The parameters are the final contract; the logic that uses them is not written yet.")]
    [SuppressMessage("Major Code Smell", "S1172:Unused method parameters should be removed", Justification = "The parameters are the final contract; the logic that uses them is not written yet.")]
    internal static Task<Results<Ok<AccessRequestDto[]>, ValidationProblem, ProblemHttpResult>> ListAsync(
        string? status, CancellationToken cancellationToken) =>
        Task.FromResult<Results<Ok<AccessRequestDto[]>, ValidationProblem, ProblemHttpResult>>(NotImplementedResult.Create());

    /// <summary><c>GET /access-requests/{id}</c>: 200 with the request, or 404. Not written yet.</summary>
    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The parameters are the final contract; the logic that uses them is not written yet.")]
    [SuppressMessage("Major Code Smell", "S1172:Unused method parameters should be removed", Justification = "The parameters are the final contract; the logic that uses them is not written yet.")]
    internal static Task<Results<Ok<AccessRequestDto>, NotFound, ProblemHttpResult>> GetAsync(
        string id, CancellationToken cancellationToken) =>
        Task.FromResult<Results<Ok<AccessRequestDto>, NotFound, ProblemHttpResult>>(NotImplementedResult.Create());
}
