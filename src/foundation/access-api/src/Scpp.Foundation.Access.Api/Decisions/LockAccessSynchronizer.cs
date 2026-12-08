using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Decisions;

/// <summary>
/// Makes the shares in Bold match a stored request: an approved request that has not ended has one share per lock, any other
/// request has none. It only ever touches shares it can recognize as its own (their external id names the request and the lock),
/// and it never creates users or invitations. Safe to repeat and safe next to another instance: what it does is derived from
/// what it reads, and what it recorded is written only if the request did not change meanwhile.
/// </summary>
internal sealed class LockAccessSynchronizer(
    IAccessRequestStore store, BoldClient bold, BoldSettings settings, BoldBudgets budgets, TimeProvider clock, ILogger<LockAccessSynchronizer> logger)
{
    private const int Rounds = 3;
    private const string ExternalIdPrefix = "scpp-access";

    internal async Task<LockAccessSyncResult> SyncAsync(string id, CancellationToken cancellationToken)
    {
        StoredAccessRequest? last = null;
        try {
            for (var round = 0; round < Rounds; round++) {
                if (await store.GetAsync(id, cancellationToken) is not { } stored) {
                    return new(LockAccessSyncOutcome.NotFound, null);
                }

                last = stored;
                if (await TrySyncAsync(stored, cancellationToken) is { } result) {
                    return result;
                }
            }
        } catch (BoldUnavailableException exception) {
            logger.LogWarning(exception, "Access request {AccessRequestId}: Bold could not be asked for the user ({FailureCategory}, status {BoldStatus}, code {BoldErrorCode})",
                id, exception.Category, exception.ProviderStatus, exception.ProviderCode);
            return new(LockAccessSyncOutcome.BoldUnavailable, last);
        } catch (GoogleUnavailableException exception) {
            logger.LogWarning(exception, "Access request {AccessRequestId}: the lock access could not be recorded ({FailureCategory})", id, exception.Category);
            return new(LockAccessSyncOutcome.Failed, last);
        }

        logger.LogWarning("Access request {AccessRequestId}: the lock access could not be recorded because the request kept changing", id);
        return new(LockAccessSyncOutcome.Failed, last);
    }

    /// <summary>One round against one version of the request. Null when the request changed under it and a new round must start.</summary>
    private async Task<LockAccessSyncResult?> TrySyncAsync(StoredAccessRequest stored, CancellationToken cancellationToken)
    {
        var request = stored.Request;
        var grant = request.Status == AccessRequestStatus.Approved && request.End > clock.GetUtcNow();
        var (userId, withoutUser) = await FindUserAsync(request, grant, cancellationToken);
        if (userId is not { } boldUserId) {
            return new(withoutUser, stored);
        }

        // The user is stored before the first share is made, so a withdrawal that comes in meanwhile knows whose shares to remove.
        var (current, done) = await ClaimUserAsync(stored, boldUserId, cancellationToken);
        if (current is null) {
            return done;
        }

        var shares = await SyncLocksAsync(current.Request, boldUserId, grant, cancellationToken);
        return await RecordAsync(current, new AccessRequestLockAccessRecord { BoldUserId = boldUserId, Locks = shares }, cancellationToken);
    }

    /// <summary>
    /// The Bold user the request's shares are for: the one recorded, or (for an approval that has none, for example one from before
    /// Bold was connected) the one with the requester's e-mail address. Users are only ever looked up. A request that never had
    /// access and is not approved needs no user: there is nothing to remove.
    /// </summary>
    private async Task<(long? UserId, LockAccessSyncOutcome Outcome)> FindUserAsync(AccessRequestRecord request, bool grant, CancellationToken cancellationToken)
    {
        if (request.LockAccess is { } recorded) {
            return (recorded.BoldUserId, LockAccessSyncOutcome.InSync);
        }

        if (!grant) {
            return (null, LockAccessSyncOutcome.InSync);
        }

        var found = await bold.FindUserIdsByEmailAsync(request.Requester.Email, cancellationToken);
        if (found.Count == 1) {
            return (found[0], LockAccessSyncOutcome.InSync);
        }

        return (null, found.Count == 0 ? LockAccessSyncOutcome.UserNotFound : LockAccessSyncOutcome.UserAmbiguous);
    }

    /// <summary>
    /// Stores a user that was only just looked up, before any share exists for it. Returns the request as stored, which is
    /// the one given when the user is stored already. Without a request, <c>Done</c> is the result to give (null: it changed, start again).
    /// </summary>
    private async Task<(StoredAccessRequest? Stored, LockAccessSyncResult? Done)> ClaimUserAsync(
        StoredAccessRequest stored, long boldUserId, CancellationToken cancellationToken)
    {
        if (stored.Request.LockAccess is not null) {
            return (stored, null);
        }

        var claimed = stored.Request with { LockAccess = new AccessRequestLockAccessRecord { BoldUserId = boldUserId, Locks = [] } };
        var (written, gone) = await WriteAsync(stored, claimed, cancellationToken);
        return (written, gone ? new LockAccessSyncResult(LockAccessSyncOutcome.NotFound, null) : null);
    }

    /// <summary>Writes what was done, unless it is what is recorded already. Null when the request changed since it was read.</summary>
    private async Task<LockAccessSyncResult?> RecordAsync(StoredAccessRequest stored, AccessRequestLockAccessRecord access, CancellationToken cancellationToken)
    {
        var outcome = access.Locks.Any(share => share.State == AccessLockShareState.Failed) ? LockAccessSyncOutcome.Failed : LockAccessSyncOutcome.InSync;
        if (stored.Request.LockAccess is { } current && current.BoldUserId == access.BoldUserId && current.Locks.SequenceEqual(access.Locks)) {
            return await ConfirmUnchangedAsync(stored, outcome, cancellationToken);
        }

        var (written, gone) = await WriteAsync(stored, stored.Request with { LockAccess = access }, cancellationToken);
        if (written is not null) {
            return new(outcome, written);
        }

        return gone ? new(LockAccessSyncOutcome.NotFound, null) : null;
    }

    /// <summary>
    /// What was done equals what is recorded, so nothing is written, but the Bold calls took time. If the request moved on meanwhile
    /// (another decision, and shares made or removed for it), what was just done may have undone that, so the work starts again.
    /// </summary>
    private async Task<LockAccessSyncResult?> ConfirmUnchangedAsync(StoredAccessRequest stored, LockAccessSyncOutcome outcome, CancellationToken cancellationToken)
    {
        if (await store.GetAsync(stored.Request.Id, cancellationToken) is not { } latest) {
            return new(LockAccessSyncOutcome.NotFound, null);
        }

        return latest.UpdateTime == stored.UpdateTime ? new(outcome, stored) : null;
    }

    /// <summary>Stores the request if it is still at the version read. <c>Written</c> is null when it changed, <c>Gone</c> when it no longer exists.</summary>
    private async Task<(StoredAccessRequest? Written, bool Gone)> WriteAsync(StoredAccessRequest stored, AccessRequestRecord next, CancellationToken cancellationToken)
    {
        var update = await store.UpdateAsync(next, stored.UpdateTime, cancellationToken);
        return update switch
        {
            { Result: AccessRequestUpdateResult.Updated, UpdateTime: { } updateTime } => (new StoredAccessRequest(next, updateTime), false),
            { Result: AccessRequestUpdateResult.NotFound } => (null, true),
            _ => (null, false),
        };
    }

    /// <summary>The locks are independent and handled at the same time, within one budget for all of them.</summary>
    private async Task<List<AccessRequestLockShareRecord>> SyncLocksAsync(AccessRequestRecord request, long userId, bool grant, CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(budgets.Sync);
        var shares = await Task.WhenAll(request.Locks.Select(lockId => SyncLockAsync(
            new LockAccessTarget(request, lockId, EnumWireName.Of(lockId, AccessJsonContext.Default.AccessLockId), userId, settings.Devices[lockId], budget.Token),
            grant, cancellationToken)));
        return [.. shares];
    }

    private async Task<AccessRequestLockShareRecord> SyncLockAsync(LockAccessTarget target, bool grant, CancellationToken cancellationToken)
    {
        var recorded = target.Request.LockAccess?.Locks.FirstOrDefault(share => share.Lock == target.Lock);
        // What a failure keeps of the lock's record.
        var kept = recorded;
        try {
            var listed = await ListSharesAsync(target);
            if (grant && recorded?.ShareId is { } recordedId && !listed.Ids.Contains(recordedId)) {
                // The recorded share is gone, so a share made now is a replacement. If its creation fails without an answer it may
                // exist all the same, and the gone id must not stand for it: a removal would "delete" the gone id, hear that it is
                // not there, and call the lock removed. Without an id the lock is unconfirmed, as after any lost answer.
                kept = recorded with { ShareId = null };
            }

            return grant
                ? await GrantAsync(target, recorded, listed)
                : await RemoveAsync(target, recorded, listed);
        } catch (BoldUnavailableException exception) {
            return Failed(target, kept, exception.Category, exception);
        } catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            // The time for Bold ran out. A share that was being made may exist all the same, which a later removal accounts for.
            return Failed(target, kept, "timeout", exception);
        }
    }

    private AccessRequestLockShareRecord Failed(LockAccessTarget target, AccessRequestLockShareRecord? recorded, string category, Exception? exception = null)
    {
        var refusal = exception as BoldUnavailableException;
        logger.LogWarning(exception, "Access request {AccessRequestId}: lock {Lock} could not be brought in line in Bold ({FailureCategory}, status {BoldStatus}, code {BoldErrorCode})",
            target.Request.Id, target.WireName, category, refusal?.ProviderStatus, refusal?.ProviderCode);
        return new AccessRequestLockShareRecord { Lock = target.Lock, State = AccessLockShareState.Failed, ShareId = recorded?.ShareId };
    }

    private async Task<AccessRequestLockShareRecord> GrantAsync(LockAccessTarget target, AccessRequestLockShareRecord? recorded, ListedShares listed)
    {
        if (listed.Own.Count > 0) {
            return Granted(target.Lock, listed.Own[0].Id);
        }

        // Bold may not show external ids. The share recorded for the lock is this API's own, for this very period (a request's period
        // never changes), so while it is still on the door it is the access: repeating the approval, or revising its comment (which
        // changes the external id), must neither fail on a duplicate nor make a second share.
        if (recorded?.ShareId is { } recordedId && listed.Ids.Contains(recordedId)) {
            return Granted(target.Lock, recordedId);
        }

        var request = target.Request;
        var period = BoldSharePeriod.Of(request.Start, request.End);
        var created = await bold.CreateShareAsync(new BoldCreateShareRequest
        {
            OrganizationId = settings.OrganizationId,
            Source = new BoldShareSourceRequest { DeviceId = target.DeviceId },
            Receiver = new BoldShareReceiverRequest { UserId = target.UserId },
            StartDate = period.StartDate,
            StartTime = period.StartTime,
            EndDate = period.EndDate,
            EndTime = period.EndTime,
            ExternalId = $"{ExternalIdPrefix}:{request.Id}:{request.History.Count - 1}:{target.WireName}",
        }, target.Budget);
        if (created is { } shareId) {
            logger.LogInformation("Access request {AccessRequestId}: lock {Lock} is shared in Bold as {BoldShareId}", request.Id, target.WireName, shareId);
            return Granted(target.Lock, shareId);
        }

        // A share with this external id exists: an earlier attempt whose answer was lost. Take it over, never make a second one.
        var existing = await ListSharesAsync(target);
        return existing.Own.Count > 0
            ? Granted(target.Lock, existing.Own[0].Id)
            : throw new BoldUnavailableException("invalid-response");
    }

    private async Task<AccessRequestLockShareRecord> RemoveAsync(LockAccessTarget target, AccessRequestLockShareRecord? recorded, ListedShares listed)
    {
        // The shares found by their external id, and the one recorded for the lock: a share whose creation was never recorded is
        // still found, and a recorded one whose external id is not listed is still deleted. Nothing else is ever deleted.
        var ids = listed.Own.Select(share => share.Id).ToHashSet();
        if (recorded?.ShareId is { } recordedId) {
            ids.Add(recordedId);
        }

        foreach (var shareId in ids) {
            await bold.DeleteShareAsync(shareId, target.Budget);
            logger.LogInformation("Access request {AccessRequestId}: share {BoldShareId} is removed from Bold", target.Request.Id, shareId);
        }

        // A lock whose share was never confirmed (the answer to its creation was lost) may still have one that this API cannot tell
        // from the shares others made. That is not "removed": it stays failed until nothing unidentifiable is left on this door.
        return ids.Count == 0 && IsUnconfirmed(recorded) && listed.HasUnidentifiable
            ? Failed(target, recorded, "unidentifiable-share")
            : new AccessRequestLockShareRecord { Lock = target.Lock, State = AccessLockShareState.Removed };
    }

    /// <summary>No share is known for the lock, but one may have been made: there is no row, or an attempt to make it failed without an answer.</summary>
    private static bool IsUnconfirmed(AccessRequestLockShareRecord? recorded) =>
        recorded is null || (recorded.State == AccessLockShareState.Failed && recorded.ShareId is null);

    private async Task<ListedShares> ListSharesAsync(LockAccessTarget target)
    {
        var prefix = $"{ExternalIdPrefix}:{target.Request.Id}:";
        var suffix = $":{target.WireName}";
        var shares = await bold.ListSharesAsync(target.UserId, target.DeviceId, target.Budget);
        var own = shares.Where(share => share.ExternalId is { } externalId &&
            externalId.StartsWith(prefix, StringComparison.Ordinal) && externalId.EndsWith(suffix, StringComparison.Ordinal));
        return new ListedShares { Own = [.. own], Ids = shares.Select(share => share.Id).ToHashSet(), HasUnidentifiable = shares.Any(share => string.IsNullOrEmpty(share.ExternalId)) };
    }

    private static AccessRequestLockShareRecord Granted(AccessLockId lockId, long shareId) =>
        new() { Lock = lockId, State = AccessLockShareState.Granted, ShareId = shareId };
}
