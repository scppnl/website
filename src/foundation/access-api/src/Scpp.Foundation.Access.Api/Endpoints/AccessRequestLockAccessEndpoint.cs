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

/// <summary>This is how a manager asks again for the shares in Bold to be brought in line with the decision after an earlier attempt could not finish (including after a withdrawal).</summary>
internal sealed class AccessRequestLockAccessEndpoint(
    IAccessRequestStore store, LockAccessSynchronizer synchronizer, AccessRequestDtoFactory dtos, ILogger<AccessRequestLockAccessEndpoint> logger)
{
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
