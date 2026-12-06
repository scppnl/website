using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Access.Api.Authentication;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.Validation;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>
/// The collection of access requests. Submitting is open to every signed-in user; reading is for managers.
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
        if (user.ToPerson() is not { } requester) {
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
            Requester = requester,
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

    /// <summary>
    /// <c>GET /access-requests?status=</c>: 200 with the requests, the ones that start first first, optionally only those of
    /// one status; 400 for any other status; or 503 when they could not be read.
    /// </summary>
    internal async Task<Results<Ok<AccessRequestDto[]>, ValidationProblem, ProblemHttpResult>> ListAsync(
        string? status, CancellationToken cancellationToken)
    {
        AccessRequestStatus? wanted = null;
        if (status is not null) {
            if (!EnumWireName.TryParse(status, AccessJsonContext.Default.AccessRequestStatus, out var parsed)) {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["Use pending, approved or rejected."] });
            }

            wanted = parsed;
        }

        try {
            var requests = await store.ListAsync(wanted, cancellationToken);
            var ordered = requests
                .OrderBy(request => request.Start)
                .ThenBy(request => request.SubmittedAt)
                .ThenBy(request => request.Id, StringComparer.Ordinal)
                .Select(request => request.ToDto())
                .ToArray();
            logger.LogInformation("Listed {RequestCount} access requests", ordered.Length);
            return TypedResults.Ok(ordered);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access requests could not be read: {FailureCategory}", exception.Category);
            return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The requests could not be read");
        }
    }

    /// <summary><c>GET /access-requests/{id}</c>: 200 with the request, 404, or 503 when it could not be read.</summary>
    internal async Task<Results<Ok<AccessRequestDto>, NotFound, ProblemHttpResult>> GetAsync(string id, CancellationToken cancellationToken)
    {
        try {
            return await store.GetAsync(id, cancellationToken) is { } stored
                ? TypedResults.Ok(stored.Request.ToDto())
                : TypedResults.NotFound();
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access request {AccessRequestId} could not be read: {FailureCategory}", id, exception.Category);
            return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The request could not be read");
        }
    }
}
