using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Access.Api.Authentication;
using Scpp.Foundation.Access.Api.Decisions;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>
/// The decision on one access request, a sub-resource that exists once a manager has decided. Managers only, and never on
/// their own request. The manager recorded with a decision is the signed-in user, never something from the body.
/// </summary>
internal sealed class AccessRequestDecisionEndpoint(
    IAccessRequestStore store, AccessDecisionNotifier notifier, TimeProvider clock, ILogger<AccessRequestDecisionEndpoint> logger)
{
    /// <summary>How often a change is tried again when another manager changed the request in between.</summary>
    private const int Attempts = 3;

    /// <summary>
    /// <c>PUT /access-requests/{id}/decision</c>: sets or replaces the decision. Idempotent. 200 with the updated request, 400
    /// for invalid input, 403 for the manager's own request, 404, 409 when others kept changing the request, or 503. With
    /// <c>notify</c> the requester is mailed the decision once it is stored, unless they were mailed it already; a mail that
    /// fails leaves the decision as it is, with <c>notified</c> false.
    /// </summary>
    internal async Task<Results<ApiResult<AccessRequestDto>, ApiErrorResult>> PutAsync(
        string id, AccessRequestDecisionDto decision, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var comment = decision.Comment?.Trim() ?? "";
        if (comment.Length > AccessRequestDecisions.MaxCommentLength) {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["comment"] = [$"Keep the comment to {AccessRequestDecisions.MaxCommentLength} characters."],
            });
        }

        var result = await ApplyAsync(id, user, (request, manager) =>
            AccessRequestDecisions.Decide(request, decision.Outcome, comment, manager, clock.GetUtcNow()), cancellationToken);
        if (result is { Kind: AccessRequestDecisionResultKind.Applied, Request: { } decided }) {
            logger.LogInformation("Access request {AccessRequestId} is {Status}", decided.Id, decided.Status);
            // The decision is stored: finish the mail even when the manager's browser goes away.
            var current = decision.Notify ? await notifier.NotifyAsync(decided, CancellationToken.None) : decided;
            return current is { } saved
                ? ApiResults.Ok(saved.ToDto(), AccessJsonContext.Default.ApiResponseAccessRequestDto)
                : Problem(AccessRequestDecisionResultKind.Conflict);
        }

        if (result.Kind == AccessRequestDecisionResultKind.NotFound) {
            return ApiResults.NotFound();
        }

        return Problem(result.Kind);
    }

    /// <summary>
    /// <c>DELETE /access-requests/{id}/decision</c>: withdraws the decision, so the request is pending again. 200 with an empty envelope; 403 for the
    /// manager's own request; 404 when the request does not exist or has no decision; 409; or 503.
    /// </summary>
    internal async Task<Results<ApiEmptyResult, ApiErrorResult>> DeleteAsync(
        string id, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var result = await ApplyAsync(id, user, (request, manager) =>
            AccessRequestDecisions.Withdraw(request, manager, clock.GetUtcNow()) is { } withdrawn
                ? new AccessRequestChange { Request = withdrawn, Changed = true }
                : null, cancellationToken);
        if (result.Kind == AccessRequestDecisionResultKind.Applied) {
            logger.LogInformation("Access request {AccessRequestId} decision withdrawn", id);
            return ApiResults.Empty();
        }

        if (result.Kind == AccessRequestDecisionResultKind.NotFound) {
            return ApiResults.NotFound();
        }

        return Problem(result.Kind);
    }

    /// <summary>
    /// Reads the request, applies the change and writes it only if nobody else changed the request since it was read. When
    /// somebody did, it starts again from the new state: a decision is never based on a request that has moved on.
    /// </summary>
    private async Task<AccessRequestDecisionResult> ApplyAsync(
        string id, ClaimsPrincipal user, Func<AccessRequestRecord, AccessRequestPerson, AccessRequestChange?> change, CancellationToken cancellationToken)
    {
        if (user.ToPerson() is not { } manager) {
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.OwnRequest);
        }

        try {
            for (var attempt = 1; attempt <= Attempts; attempt++) {
                if (await TryApplyAsync(id, manager, change, cancellationToken) is { } result) {
                    return result;
                }
            }

            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.Conflict);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access request {AccessRequestId} could not be changed: {FailureCategory}", id, exception.Category);
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.Unavailable);
        }
    }

    /// <summary>One attempt; null when the request changed in between and the attempt has to be made again.</summary>
    private async Task<AccessRequestDecisionResult?> TryApplyAsync(
        string id, AccessRequestPerson manager, Func<AccessRequestRecord, AccessRequestPerson, AccessRequestChange?> change, CancellationToken cancellationToken)
    {
        if (await store.GetAsync(id, cancellationToken) is not { } stored) {
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.NotFound);
        }

        // Four eyes: the requester's own e-mail address, compared as the API stores them (lowercase).
        if (stored.Request.Requester.Email == manager.Email) {
            logger.LogWarning("Access request {AccessRequestId}: a manager tried to decide on their own request", id);
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.OwnRequest);
        }

        if (change(stored.Request, manager) is not { } next) {
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.NotFound);
        }

        if (!next.Changed) {
            return new(AccessRequestDecisionResultKind.Applied, stored.Request);
        }

        return await store.UpdateAsync(next.Request, stored.UpdateTime, cancellationToken) switch
        {
            AccessRequestUpdateResult.Updated => new(AccessRequestDecisionResultKind.Applied, next.Request),
            AccessRequestUpdateResult.NotFound => AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.NotFound),
            _ => null,
        };
    }

    private static ApiErrorResult Problem(AccessRequestDecisionResultKind kind) => kind switch
    {
        AccessRequestDecisionResultKind.OwnRequest => ApiResults.Forbidden("You cannot decide on your own request"),
        AccessRequestDecisionResultKind.Conflict => ApiResults.Conflict("The request was changed by someone else; try again"),
        _ => ApiResults.Unavailable("The decision could not be saved"),
    };
}
