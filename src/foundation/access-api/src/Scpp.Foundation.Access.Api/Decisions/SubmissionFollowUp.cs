using Scpp.Foundation.Access.Api.Email;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Decisions;

/// <summary>
/// What happens once a new request is stored: the board hears about a pending one; an approved one gets its locks and then the mails.
/// It takes no cancellation token on purpose: the work is finished when the requester closes the page.
/// </summary>
internal sealed class SubmissionFollowUp(
    IAccessRequestStore store, IAccessRequestEmailSender email, AccessDecisionNotifier notifier, LockAccessSynchronizer synchronizer,
    ILogger<SubmissionFollowUp> logger)
{
    /// <summary>The request as it is stored now.</summary>
    internal async Task<StoredAccessRequest> CompleteAsync(StoredAccessRequest created, string memberId)
    {
        if (created.Request.Status == AccessRequestStatus.Approved) {
            return await CompleteApprovalAsync(created, memberId);
        }

        var request = created.Request;
        await MailBoardOnceAsync(request,
            () => store.TryClaimBoardNotificationAsync(memberId, request.SubmittedAt, CancellationToken.None),
            () => email.SendSubmittedAsync(request, CancellationToken.None));
        return created;
    }

    private async Task<StoredAccessRequest> CompleteApprovalAsync(StoredAccessRequest approved, string memberId)
    {
        var sync = await synchronizer.SyncAsync(approved.Request.Id, CancellationToken.None);
        var latest = sync.Request ?? approved;
        if (sync.Supersedes(approved)) {
            logger.LogInformation("Access request {AccessRequestId}: the automatic approval was replaced by a manager's decision while Bold was brought in line",
                approved.Request.Id);
            return latest;
        }

        // Nobody is told they have access that is not in place. The board is always told, without the hourly limit.
        if (sync.Outcome != LockAccessSyncOutcome.InSync) {
            await email.SendLockAccessFailedAsync(latest.Request, CancellationToken.None);
            return latest;
        }

        // The period ended while the request was handled: the access is not there to announce, and there is nothing left to retry.
        if (!sync.GrantsEveryLock) {
            logger.LogInformation("Access request {AccessRequestId}: its period ended before its locks were shared, so nobody is mailed",
                approved.Request.Id);
            return latest;
        }

        // Together, to stay within the time Cloud Run gives a request.
        var requester = notifier.NotifyAsync(latest.Request, CancellationToken.None);
        var board = MailBoardOnceAsync(latest.Request,
            () => store.TryClaimApprovalNotificationAsync(memberId, latest.Request.SubmittedAt, CancellationToken.None),
            () => email.SendApprovedAutomaticallyAsync(latest.Request, CancellationToken.None));
        await Task.WhenAll(requester, board);
        return await requester ?? await ReadAsync(latest);
    }

    private async Task MailBoardOnceAsync(AccessRequestRecord request, Func<Task<bool>> claim, Func<Task<AccessEmailDelivery>> send)
    {
        try {
            if (await claim()) {
                await send();
            }
        } catch (GoogleUnavailableException exception) {
            logger.LogWarning(exception, "Access request {AccessRequestId}: board e-mail claim could not be confirmed ({FailureCategory})", request.Id, exception.Category);
        }
    }

    /// <summary>The notifier gives no answer when the request moved on or could not be read.</summary>
    private async Task<StoredAccessRequest> ReadAsync(StoredAccessRequest known)
    {
        try {
            return await store.GetAsync(known.Request.Id, CancellationToken.None) ?? known;
        } catch (GoogleUnavailableException exception) {
            logger.LogWarning(exception, "Access request {AccessRequestId} could not be read again: {FailureCategory}", known.Request.Id, exception.Category);
            return known;
        }
    }
}
