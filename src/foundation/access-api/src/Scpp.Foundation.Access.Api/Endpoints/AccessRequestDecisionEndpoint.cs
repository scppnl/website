using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Access.Api.Authentication;
using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Api.Decisions;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Reservations;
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
    IAccessRequestStore store, AccessDecisionNotifier notifier, LockAccessSynchronizer synchronizer, BoldClient bold, AccessRequestDtoFactory dtos, TimeProvider clock,
    ILogger<AccessRequestDecisionEndpoint> logger)
{
    /// <summary>
    /// <c>PUT /access/requests/{id}/decision</c>: sets or replaces the decision, if the request is still at the version in
    /// <c>If-Match</c>. Idempotent. 200 with the updated request (and its new <c>revision</c>), 400 for invalid input, 403 for the
    /// manager's own request, 404, 412 when the request changed since the manager saw it, 428 without <c>If-Match</c>, or 503.
    /// With <c>notify</c>, a saved decision is mailed once. A 409 means the notifier could not confirm the final decision.
    /// An approval first looks the requester up in Bold by e-mail address (never creating anyone): 409 <c>bold-user-not-found</c> or
    /// <c>bold-user-ambiguous</c>, 409 <c>bold-user-changed</c> (the address now belongs to another Bold user than the one earlier shares
    /// were made for, which a rejection or withdrawal has to revoke first), 409 <c>period-not-supported</c> (the period starts or ends in
    /// the hour that occurs twice when summer time ends), or 502 <c>bold-unavailable</c>, and nothing is saved. After a saved decision the shares in Bold are
    /// brought in line with it; 502 <c>lock-access-failed</c> means the decision is saved but a lock is not in line yet (an approval
    /// that is not in line yet is not mailed), which <c>PUT /access/requests/{id}/lock-access</c> or a repeat of this call fixes.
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

        if (ConditionalRequests.RevisionOf(ifMatch) is not { } revision) {
            return ConditionalRequests.PreconditionRequired();
        }

        var approving = decision.Outcome == AccessDecisionOutcome.Approved;
        var result = await ApplyAsync(id, revision, user, new DecisionChange
        {
            Apply = (request, manager) => AccessRequestDecisions.Decide(request, decision.Outcome, comment, manager, clock.GetUtcNow()),
            NeedsBoldUser = approving,
        }, cancellationToken);
        if (result is { Kind: AccessRequestDecisionResultKind.Applied, Stored: { } decided }) {
            logger.LogInformation("Access request {AccessRequestId} is {Status}", decided.Request.Id, decided.Request.Status);
            return await FinishAsync(decided, decision.Notify, approving, cancellationToken);
        }

        if (result.Kind == AccessRequestDecisionResultKind.NotFound) {
            return ApiResults.NotFound();
        }

        return Problem(result.Kind);
    }

    /// <summary>
    /// <c>DELETE /access/requests/{id}/decision</c>: withdraws the decision, so the request is pending again, if the request is
    /// still at the version in <c>If-Match</c>, and removes its shares from Bold. 200 with the updated request (and its new
    /// <c>revision</c>); 403 for the manager's own request; 404 when the request does not exist or has no decision; 412; 428 without
    /// <c>If-Match</c>; 412 when another manager decided meanwhile; 502 <c>lock-access-failed</c> when the withdrawal is saved but a share could not be removed yet; or 503.
    /// </summary>
    internal async Task<Results<ApiResult<AccessRequestDto>, ApiErrorResult>> DeleteAsync(
        string id, string? ifMatch, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (ConditionalRequests.RevisionOf(ifMatch) is not { } revision) {
            return ConditionalRequests.PreconditionRequired();
        }

        var result = await ApplyAsync(id, revision, user, new DecisionChange
        {
            Apply = (request, manager) => AccessRequestDecisions.Withdraw(request, manager, clock.GetUtcNow()) is { } withdrawn
                ? new AccessRequestChange { Request = withdrawn, Changed = true }
                : null,
        }, cancellationToken);
        if (result is { Kind: AccessRequestDecisionResultKind.Applied, Stored: { } withdrawnRequest }) {
            logger.LogInformation("Access request {AccessRequestId} decision withdrawn", id);
            var sync = await synchronizer.SyncAsync(id, CancellationToken.None);
            if (Superseded(withdrawnRequest, sync)) {
                return ConditionalRequests.Stale();
            }

            return sync.Outcome == LockAccessSyncOutcome.InSync
                ? ApiResults.Ok(await dtos.CreateAsync(sync.Request ?? withdrawnRequest, cancellationToken), AccessJsonContext.Default.ApiResponseAccessRequestDto)
                : BoldProblems.LockAccessFailed();
        }

        if (result.Kind == AccessRequestDecisionResultKind.NotFound) {
            return ApiResults.NotFound();
        }

        return Problem(result.Kind);
    }

    /// <summary>
    /// After a saved decision: brings Bold in line with it, then mails it when asked. Runs to the end even when the manager's browser
    /// goes away. Nobody is told they have access that is not in place yet, so an approval that is not in line in Bold is not mailed:
    /// the manager repeats the decision once Bold is in line.
    /// </summary>
    private async Task<Results<ApiResult<AccessRequestDto>, ApiErrorResult>> FinishAsync(StoredAccessRequest decided, bool notify, bool approving, CancellationToken cancellationToken)
    {
        var sync = await synchronizer.SyncAsync(decided.Request.Id, CancellationToken.None);
        if (Superseded(decided, sync)) {
            return ConditionalRequests.Stale();
        }

        var inLine = sync.Outcome == LockAccessSyncOutcome.InSync;
        var latest = sync.Request ?? decided;
        var current = notify && (inLine || !approving) ? await notifier.NotifyAsync(latest.Request, CancellationToken.None) : latest;
        if (current is not { } saved) {
            return ApiResults.Conflict("The decision was saved but its final state could not be confirmed; reload the request");
        }

        return inLine
            ? ApiResults.Ok(await dtos.CreateAsync(saved, cancellationToken), AccessJsonContext.Default.ApiResponseAccessRequestDto)
            : BoldProblems.LockAccessFailed();
    }

    /// <summary>
    /// Whether another manager decided on the request while its shares were being synchronized. The sync brings Bold in line with
    /// whatever is stored then, so its result can describe their decision, not the one this manager saved: that one is neither mailed
    /// nor reported as this manager's (and its revision would let them undo the newer decision). Every decision adds a history entry.
    /// </summary>
    private bool Superseded(StoredAccessRequest saved, LockAccessSyncResult sync)
    {
        if (sync.Request is not { } latest || latest.Request.History.Count == saved.Request.History.Count) {
            return false;
        }

        logger.LogInformation("Access request {AccessRequestId}: the decision was replaced by a newer one while Bold was brought in line", saved.Request.Id);
        return true;
    }

    /// <summary>
    /// Reads the request, applies the change and writes it only if the request is still at <paramref name="revision"/>, the version
    /// the manager saw. Firestore checks that again when it writes, so a change made in between is never overwritten, and nothing
    /// is retried on a newer state: the manager has to look at what changed first.
    /// </summary>
    private async Task<AccessRequestDecisionResult> ApplyAsync(
        string id, string revision, ClaimsPrincipal user, DecisionChange change, CancellationToken cancellationToken)
    {
        if (user.ToPerson() is not { } manager) {
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.OwnRequest);
        }

        try {
            return await TryApplyAsync(id, revision, manager, change, cancellationToken);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access request {AccessRequestId} could not be changed: {FailureCategory}", id, exception.Category);
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.Unavailable);
        } catch (BoldUnavailableException exception) {
            logger.LogError(exception, "Access request {AccessRequestId} could not be approved, Bold could not be asked: {FailureCategory} (status {BoldStatus}, code {BoldErrorCode})",
                id, exception.Category, exception.ProviderStatus, exception.ProviderCode);
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.BoldUnavailable);
        }
    }

    private async Task<AccessRequestDecisionResult> TryApplyAsync(
        string id, string revision, AccessRequestPerson manager, DecisionChange change, CancellationToken cancellationToken)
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

        // An approval needs the requester's Bold user, found by e-mail address and never created. Without it nothing is written.
        var (boldUserId, refusal) = change.NeedsBoldUser ? await FindBoldUserAsync(stored, cancellationToken) : (null, null);
        if (refusal is { } kind) {
            return AccessRequestDecisionResult.Of(kind);
        }

        if (change.Apply(stored.Request, manager) is not { } changed) {
            return AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.NotFound);
        }

        var next = boldUserId is { } userId ? WithBoldUser(changed, userId) : changed;
        return next.Changed ? await WriteAsync(next.Request, stored, cancellationToken) : new(AccessRequestDecisionResultKind.Applied, stored);
    }

    private async Task<(long? UserId, AccessRequestDecisionResultKind? Refusal)> FindBoldUserAsync(StoredAccessRequest stored, CancellationToken cancellationToken)
    {
        var request = stored.Request;
        if (!BoldSharePeriod.IsRepresentable(request.Start, request.End)) {
            logger.LogInformation("Access request {AccessRequestId}: the period starts or ends in the hour that occurs twice, Bold cannot take it", request.Id);
            return (null, AccessRequestDecisionResultKind.PeriodNotSupported);
        }

        var found = await bold.FindUserIdsByEmailAsync(request.Requester.Email, cancellationToken);
        if (found.Count == 1) {
            return IsOtherUser(request, found[0]) ? (null, AccessRequestDecisionResultKind.BoldUserChanged) : (found[0], null);
        }

        logger.LogInformation("Access request {AccessRequestId}: {BoldUserCount} Bold users have the requester's e-mail address", request.Id, found.Count);
        return (null, found.Count == 0 ? AccessRequestDecisionResultKind.BoldUserNotFound : AccessRequestDecisionResultKind.BoldUserAmbiguous);
    }

    /// <summary>
    /// Whether the shares of an earlier approval were made for another Bold user than <paramref name="userId"/>, and may still be there.
    /// They are only out of the way once every lock of the request is recorded as removed: a rejection or withdrawal does that.
    /// </summary>
    private bool IsOtherUser(AccessRequestRecord request, long userId)
    {
        if (request.LockAccess is not { } access || access.BoldUserId == userId) {
            return false;
        }

        var revoked = request.Locks.All(requested => access.Locks.Any(row => row.Lock == requested && row.State == AccessLockShareState.Removed));
        if (!revoked) {
            logger.LogWarning("Access request {AccessRequestId}: the requester's e-mail address belongs to another Bold user than the one its shares were made for", request.Id);
        }

        return !revoked;
    }

    private async Task<AccessRequestDecisionResult> WriteAsync(AccessRequestRecord next, StoredAccessRequest stored, CancellationToken cancellationToken)
    {
        var update = await store.UpdateAsync(next, stored.UpdateTime, cancellationToken);
        return update switch
        {
            { Result: AccessRequestUpdateResult.Updated, UpdateTime: { } updateTime } =>
                new(AccessRequestDecisionResultKind.Applied, new StoredAccessRequest(next, updateTime)),
            { Result: AccessRequestUpdateResult.NotFound } => AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.NotFound),
            _ => AccessRequestDecisionResult.Of(AccessRequestDecisionResultKind.Stale),
        };
    }

    /// <summary>The change with the Bold user to share with stored along, which is a change to write even when the decision is in place.</summary>
    private static AccessRequestChange WithBoldUser(AccessRequestChange change, long boldUserId)
    {
        var stored = change.Request.LockAccess;
        var access = (stored ?? new AccessRequestLockAccessRecord { BoldUserId = boldUserId, Locks = [] }) with { BoldUserId = boldUserId };
        return new()
        {
            Request = change.Request with { LockAccess = access },
            Changed = change.Changed || stored?.BoldUserId != boldUserId,
        };
    }

    private static ApiErrorResult Problem(AccessRequestDecisionResultKind kind) => kind switch
    {
        AccessRequestDecisionResultKind.OwnRequest => ApiResults.Forbidden("You cannot decide on your own request"),
        AccessRequestDecisionResultKind.Stale => ConditionalRequests.Stale(),
        AccessRequestDecisionResultKind.BoldUserNotFound => BoldProblems.UserNotFound(),
        AccessRequestDecisionResultKind.BoldUserAmbiguous => BoldProblems.UserAmbiguous(),
        AccessRequestDecisionResultKind.BoldUserChanged => BoldProblems.UserChanged(),
        AccessRequestDecisionResultKind.PeriodNotSupported => BoldProblems.PeriodNotSupported(),
        AccessRequestDecisionResultKind.BoldUnavailable => BoldProblems.Unavailable(),
        _ => ApiResults.Unavailable("The decision could not be saved"),
    };
}
