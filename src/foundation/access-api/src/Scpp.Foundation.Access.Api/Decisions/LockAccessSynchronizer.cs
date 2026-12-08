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
    IAccessRequestStore store, BoldClient bold, BoldSettings settings, TimeProvider clock, ILogger<LockAccessSynchronizer> logger)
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
            logger.LogWarning(exception, "Access request {AccessRequestId}: Bold could not be asked for the user ({FailureCategory})", id, exception.Category);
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

        var shares = new List<AccessRequestLockShareRecord>();
        foreach (var lockId in request.Locks) {
            shares.Add(await SyncLockAsync(request, lockId, boldUserId, grant, cancellationToken));
        }

        return await RecordAsync(stored, new AccessRequestLockAccessRecord { BoldUserId = boldUserId, Locks = shares }, cancellationToken);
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

    /// <summary>Writes what was done, unless it is what is recorded already. Null when the request changed since it was read.</summary>
    private async Task<LockAccessSyncResult?> RecordAsync(StoredAccessRequest stored, AccessRequestLockAccessRecord access, CancellationToken cancellationToken)
    {
        var outcome = access.Locks.Any(share => share.State == AccessLockShareState.Failed) ? LockAccessSyncOutcome.Failed : LockAccessSyncOutcome.InSync;
        if (stored.Request.LockAccess is { } current && current.BoldUserId == access.BoldUserId && current.Locks.SequenceEqual(access.Locks)) {
            return new(outcome, stored);
        }

        var next = stored.Request with { LockAccess = access };
        var update = await store.UpdateAsync(next, stored.UpdateTime, cancellationToken);
        return update switch
        {
            { Result: AccessRequestUpdateResult.Updated, UpdateTime: { } updateTime } => new(outcome, new StoredAccessRequest(next, updateTime)),
            { Result: AccessRequestUpdateResult.NotFound } => new(LockAccessSyncOutcome.NotFound, null),
            _ => null,
        };
    }

    private async Task<AccessRequestLockShareRecord> SyncLockAsync(
        AccessRequestRecord request, AccessLockId lockId, long userId, bool grant, CancellationToken cancellationToken)
    {
        var recorded = request.LockAccess?.Locks.FirstOrDefault(share => share.Lock == lockId);
        var target = new LockAccessTarget(request, lockId, EnumWireName.Of(lockId, AccessJsonContext.Default.AccessLockId), userId, settings.Devices[lockId]);
        try {
            var own = await OwnSharesAsync(target, cancellationToken);
            return grant
                ? await GrantAsync(target, own, cancellationToken)
                : await RemoveAsync(target, recorded, own, cancellationToken);
        } catch (BoldUnavailableException exception) {
            logger.LogWarning(exception, "Access request {AccessRequestId}: lock {Lock} could not be brought in line in Bold ({FailureCategory})",
                request.Id, target.WireName, exception.Category);
            return new AccessRequestLockShareRecord { Lock = lockId, State = AccessLockShareState.Failed, ShareId = recorded?.ShareId };
        }
    }

    private async Task<AccessRequestLockShareRecord> GrantAsync(LockAccessTarget target, IReadOnlyList<BoldShare> own, CancellationToken cancellationToken)
    {
        if (own.Count > 0) {
            return Granted(target.Lock, own[0].Id);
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
        }, cancellationToken);
        if (created is { } shareId) {
            logger.LogInformation("Access request {AccessRequestId}: lock {Lock} is shared in Bold as {BoldShareId}", request.Id, target.WireName, shareId);
            return Granted(target.Lock, shareId);
        }

        // A share with this external id exists: an earlier attempt whose answer was lost. Take it over, never make a second one.
        var existing = await OwnSharesAsync(target, cancellationToken);
        return existing.Count > 0
            ? Granted(target.Lock, existing[0].Id)
            : throw new BoldUnavailableException("invalid-response");
    }

    private async Task<AccessRequestLockShareRecord> RemoveAsync(
        LockAccessTarget target, AccessRequestLockShareRecord? recorded, IReadOnlyList<BoldShare> own, CancellationToken cancellationToken)
    {
        // The shares found by their external id, and the one recorded for the lock: a share whose creation was never recorded is
        // still found, and a recorded one whose external id is not listed is still deleted. Nothing else is ever deleted.
        var ids = own.Select(share => share.Id).ToHashSet();
        if (recorded?.ShareId is { } recordedId) {
            ids.Add(recordedId);
        }

        foreach (var shareId in ids) {
            await bold.DeleteShareAsync(shareId, cancellationToken);
            logger.LogInformation("Access request {AccessRequestId}: share {BoldShareId} is removed from Bold", target.Request.Id, shareId);
        }

        return new AccessRequestLockShareRecord { Lock = target.Lock, State = AccessLockShareState.Removed };
    }

    private async Task<IReadOnlyList<BoldShare>> OwnSharesAsync(LockAccessTarget target, CancellationToken cancellationToken)
    {
        var prefix = $"{ExternalIdPrefix}:{target.Request.Id}:";
        var suffix = $":{target.WireName}";
        var shares = await bold.ListSharesAsync(target.UserId, target.DeviceId, cancellationToken);
        return [.. shares.Where(share => share.ExternalId is { } externalId &&
            externalId.StartsWith(prefix, StringComparison.Ordinal) && externalId.EndsWith(suffix, StringComparison.Ordinal))];
    }

    private static AccessRequestLockShareRecord Granted(AccessLockId lockId, long shareId) =>
        new() { Lock = lockId, State = AccessLockShareState.Granted, ShareId = shareId };
}
