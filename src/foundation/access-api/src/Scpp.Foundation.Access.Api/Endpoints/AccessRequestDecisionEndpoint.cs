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
/// their own request. The manager recorded with a decision is the signed-in user, never something from the body. Every change
/// names, in <c>If-Match</c>, the version of the request the manager saw, and is refused when the request has moved on since:
/// a decision (or an undo) is only ever applied to the request the manager looked at.
/// </summary>
internal sealed class AccessRequestDecisionEndpoint(
    IAccessRequestStore store, AccessDecisionNotifier notifier, TimeProvider clock, ILogger<AccessRequestDecisionEndpoint> logger)
{
    /// <summary>
    /// <c>PUT /access/requests/{id}/decision</c>: sets or replaces the decision, if the request is still at the version in
    /// <c>If-Match</c>. Idempotent. 200 with the updated request (and its new <c>revision</c>), 400 for invalid input, 403 for the
    /// manager's own request, 404, 412 when the request changed since the manager saw it, 428 without <c>If-Match</c>, or 503.
    /// With <c>notify</c>, a saved decision is mailed once. A 409 means the notifier could not confirm the final decision.
    /// </summary>
    internal async Task<Results<ApiResult<AccessRequestDto>, ApiErrorResult>> PutAsync(
        string id, AccessRequestDecisionDto decision, string? ifMatch, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var comment = decision.Comment?.Trim() ?? "";
        if (comment.Length > AccessRequestDecisions.MaxCommentLength) {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["comment"] = [$"Keep the comment to {AccessRequestDecisions.MaxCommentLength} characters."],
            });
        }

        if (RevisionOf(ifMatch) is not { } revision) {
            return PreconditionRequired();
        }

        var result = await ApplyAsync(id, revision, user, (request, manager) =>
            AccessRequestDecisions.Decide(request, decision.Outcome, comment, manager, clock.GetUtcNow()), cancellationToken);
        if (result is { Kind: AccessRequestDecisionResultKind.Applied, Stored: { } decided }) {
            logger.LogInformation("Access request {AccessRequestId} is {Status}", decided.Request.Id, decided.Request.Status);
            // The decision is stored: finish the mail even when the manager's browser goes away.
            var current = decision.Notify ? await notifier.NotifyAsync(decided.Request, CancellationToken.None) : decided;
            return current is { } saved
                ? ApiResults.Ok(saved.ToDto(), AccessJsonContext.Default.ApiResponseAccessRequestDto)
                : ApiResults.Conflict("The decision was saved but its final state could not be confirmed; reload the request");
        }

        if (result.Kind == AccessRequestDecisionResultKind.NotFound) {
            return ApiResults.NotFound();
        }

        return Problem(result.Kind);
    }

    /// <summary>
    /// <c>DELETE /access/requests/{id}/decision</c>: withdraws the decision, so the request is pending again, if the request is
    /// still at the version in <c>If-Match</c>. 200 with the updated request (and its new <c>revision</c>); 403 for the manager's own
    /// request; 404 when the request does not exist or has no decision; 412; 428 without <c>If-Match</c>; or 503.
    /// </summary>
    internal async Task<Results<ApiResult<AccessRequestDto>, ApiErrorResult>> DeleteAsync(
        string id, string? ifMatch, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (RevisionOf(ifMatch) is not { } revision) {
            return PreconditionRequired();
        }

        var result = await ApplyAsync(id, revision, user, (request, manager) =>
            AccessRequestDecisions.Withdraw(request, manager, clock.GetUtcNow()) is { } withdrawn
                ? new AccessRequestChange { Request = withdrawn, Changed = true }
                : null, cancellationToken);
        if (result is { Kind: AccessRequestDecisionResultKind.Applied, Stored: { } withdrawnRequest }) {
            logger.LogInformation("Access request {AccessRequestId} decision withdrawn", id);
            return ApiResults.Ok(withdrawnRequest.ToDto(), AccessJsonContext.Default.ApiResponseAccessRequestDto);
        }

        if (result.Kind == AccessRequestDecisionResultKind.NotFound) {
            return ApiResults.NotFound();
        }

        return Problem(result.Kind);
    }

    /// <summary>
    /// The version in an <c>If-Match</c> header: one strong entity tag, which is the quoted <c>revision</c> the API handed out.
    /// Null when there is none, or when it is anything else (a weak tag, a list, <c>*</c>), because none of those names the
    /// request the manager saw.
    /// </summary>
    private static string? RevisionOf(string? ifMatch)
    {
        var value = ifMatch?.Trim();
        return value is { Length: > 2 } && value[0] == '"' && value[^1] == '"' && value.IndexOf('"', 1) == value.Length - 1
            ? value[1..^1]
            : null;
    }

    /// <summary>
    /// Reads the request, applies the change and writes it only if the request is still at <paramref name="revision"/>, the version
    /// the manager saw. Firestore checks that again when it writes, so a change made in between is never overwritten, and nothing
    /// is retried on a newer state: the manager has to look at what changed first.
    /// </summary>
    private async Task<AccessRequestDecisionResult> ApplyAsync(
        string id, string revision, ClaimsPrincipal user, Func<AccessRequestRecord, AccessRequestPerson, AccessRequestChange?> change, CancellationToken cancellationToken)
    {
        if (user.ToPerson() is not { } manager) {
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.OwnRequest);
        }

        try {
            return await TryApplyAsync(id, revision, manager, change, cancellationToken);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access request {AccessRequestId} could not be changed: {FailureCategory}", id, exception.Category);
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.Unavailable);
        }
    }

    private async Task<AccessRequestDecisionResult> TryApplyAsync(
        string id, string revision, AccessRequestPerson manager, Func<AccessRequestRecord, AccessRequestPerson, AccessRequestChange?> change, CancellationToken cancellationToken)
    {
        if (await store.GetAsync(id, cancellationToken) is not { } stored) {
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.NotFound);
        }

        // Four eyes: the requester's own e-mail address, compared as the API stores them (lowercase).
        if (stored.Request.Requester.Email == manager.Email) {
            logger.LogWarning("Access request {AccessRequestId}: a manager tried to decide on their own request", id);
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.OwnRequest);
        }

        if (stored.UpdateTime != revision) {
            logger.LogInformation("Access request {AccessRequestId}: the change was based on an older version", id);
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.Stale);
        }

        if (change(stored.Request, manager) is not { } next) {
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.NotFound);
        }

        if (!next.Changed) {
            return new(AccessRequestDecisionResultKind.Applied, stored);
        }

        var update = await store.UpdateAsync(next.Request, stored.UpdateTime, cancellationToken);
        return update switch
        {
            { Result: AccessRequestUpdateResult.Updated, UpdateTime: { } updateTime } =>
                new(AccessRequestDecisionResultKind.Applied, new StoredAccessRequest(next.Request, updateTime)),
            { Result: AccessRequestUpdateResult.NotFound } => AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.NotFound),
            _ => AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.Stale),
        };
    }

    private static ApiErrorResult PreconditionRequired() =>
        ApiResults.Error(StatusCodes.Status428PreconditionRequired, "precondition-required",
            "Send the revision of the request you saw in the If-Match header.");

    private static ApiErrorResult Problem(AccessRequestDecisionResultKind kind) => kind switch
    {
        AccessRequestDecisionResultKind.OwnRequest => ApiResults.Forbidden("You cannot decide on your own request"),
        AccessRequestDecisionResultKind.Stale => ApiResults.Error(StatusCodes.Status412PreconditionFailed, "precondition-failed",
            "The request was changed by someone else since you loaded it; reload it and decide again"),
        _ => ApiResults.Unavailable("The decision could not be saved"),
    };
}
