using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Access.Api.Authentication;
using Scpp.Foundation.Access.Api.Decisions;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>
/// The smart-lock access of one request, which follows its decision. Managers only, and never on their own request. This is how a
/// manager asks again for the shares in Bold to be brought in line with the decision after an earlier attempt could not finish
/// (including after a withdrawal). It changes nothing about the decision.
/// </summary>
internal sealed class AccessRequestLockAccessEndpoint(
    IAccessRequestStore store, LockAccessSynchronizer synchronizer, AccessRequestDtoFactory dtos, ILogger<AccessRequestLockAccessEndpoint> logger)
{
    /// <summary>
    /// <c>PUT /access/requests/{id}/lock-access</c>: brings the shares in Bold in line with the request's current decision, if the
    /// request is still at the version in <c>If-Match</c>. Idempotent. 200 with the request, 403 for the manager's own request, 404,
    /// 409 <c>bold-user-not-found</c> or <c>bold-user-ambiguous</c>, 412, 428 without <c>If-Match</c>, 502 <c>bold-unavailable</c> or
    /// <c>lock-access-failed</c>, or 503.
    /// </summary>
    internal async Task<Results<ApiResult<AccessRequestDto>, ApiErrorResult>> PutAsync(
        string id, string? ifMatch, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (ConditionalRequests.RevisionOf(ifMatch) is not { } revision) {
            return ConditionalRequests.PreconditionRequired();
        }

        if (await RefusalAsync(id, revision, user, cancellationToken) is { } refusal) {
            return refusal;
        }

        var sync = await synchronizer.SyncAsync(id, cancellationToken);
        return sync switch
        {
            { Outcome: LockAccessSyncOutcome.InSync, Request: { } synced } =>
                ApiResults.Ok(await dtos.CreateAsync(synced, cancellationToken), AccessJsonContext.Default.ApiResponseAccessRequestDto),
            { Outcome: LockAccessSyncOutcome.NotFound } => ApiResults.NotFound(),
            { Outcome: LockAccessSyncOutcome.UserNotFound } => BoldProblems.UserNotFound(),
            { Outcome: LockAccessSyncOutcome.UserAmbiguous } => BoldProblems.UserAmbiguous(),
            { Outcome: LockAccessSyncOutcome.BoldUnavailable } => BoldProblems.Unavailable(),
            _ => BoldProblems.LockAccessFailed(),
        };
    }

    /// <summary>Why the manager may not change this request's lock access now; null when they may.</summary>
    private async Task<ApiErrorResult?> RefusalAsync(string id, string revision, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (user.ToPerson() is not { } manager) {
            return ApiResults.Forbidden("You cannot decide on your own request");
        }

        try {
            if (await store.GetAsync(id, cancellationToken) is not { } stored) {
                return ApiResults.NotFound();
            }

            if (stored.Request.Requester.Email == manager.Email) {
                logger.LogWarning("Access request {AccessRequestId}: a manager tried to change the lock access of their own request", id);
                return ApiResults.Forbidden("You cannot decide on your own request");
            }

            return stored.UpdateTime != revision ? ConditionalRequests.Stale() : null;
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access request {AccessRequestId} could not be read: {FailureCategory}", id, exception.Category);
            return ApiResults.Unavailable("The request could not be read");
        }
    }
}
