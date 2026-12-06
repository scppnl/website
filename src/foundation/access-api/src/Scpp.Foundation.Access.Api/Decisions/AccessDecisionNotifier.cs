using Scpp.Foundation.Access.Api.Email;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Decisions;

/// <summary>Claims and records decision e-mail in Firestore so concurrent managers share the same delivery state.</summary>
internal sealed class AccessDecisionNotifier(IAccessRequestStore store, IAccessRequestEmailSender sender, ILogger<AccessDecisionNotifier> logger)
{
    private const int Attempts = 3;

    /// <summary>Mails the stored revision. Returns null when the decision changed or its current state could not be confirmed.</summary>
    internal async Task<StoredAccessRequest?> NotifyAsync(AccessRequestRecord decided, CancellationToken cancellationToken)
    {
        try {
            return await TryNotifyAsync(decided, cancellationToken);
        } catch (GoogleUnavailableException exception) {
            logger.LogWarning(exception, "Access request {AccessRequestId}: e-mail claim could not be confirmed ({FailureCategory})", decided.Id, exception.Category);
            return null;
        }
    }

    private async Task<StoredAccessRequest?> TryNotifyAsync(AccessRequestRecord decided, CancellationToken cancellationToken)
    {
        // History is append-only. Its zero-based position identifies a revision even when two decisions share a timestamp.
        var revision = decided.History.Count - 1;
        var claim = Guid.NewGuid().ToString("N");
        for (var attempt = 0; attempt < Attempts; attempt++) {
            if (await store.GetAsync(decided.Id, cancellationToken) is not { } stored || !IsCurrent(stored.Request, revision)) {
                return null;
            }

            var request = stored.Request;
            var entry = request.History[revision];
            if (request.Decision!.Notified || entry.NotificationClaim is not null) {
                return stored;
            }

            var claimed = AccessRequestDecisions.SetNotification(request, revision, entry with { NotificationClaim = claim });
            if (await store.UpdateAsync(claimed, stored.UpdateTime, cancellationToken) is { Result: AccessRequestUpdateResult.Updated }) {
                var delivery = await sender.SendDecisionAsync(request, cancellationToken);
                return await CompleteAsync(request.Id, revision, claim, delivery, cancellationToken);
            }
        }

        return null;
    }

    private async Task<StoredAccessRequest?> CompleteAsync(
        string id, int revision, string claim, AccessEmailDelivery delivery, CancellationToken cancellationToken)
    {
        string failure = "conflict";
        for (var attempt = 0; attempt < Attempts; attempt++) {
            try {
                if (await store.GetAsync(id, cancellationToken) is not { } stored) {
                    return null;
                }

                var request = stored.Request;
                // A lost response from Gmail leaves the claim in place. Retrying could send a second e-mail.
                if (delivery == AccessEmailDelivery.Unconfirmed || revision >= request.History.Count ||
                    request.History[revision] is not { NotificationClaim: { } owner } entry || owner != claim) {
                    return IsCurrent(request, revision) ? stored : null;
                }

                var completed = AccessRequestDecisions.SetNotification(request, revision,
                    entry with { NotificationClaim = null, Notified = delivery == AccessEmailDelivery.Accepted });
                var result = await store.UpdateAsync(completed, stored.UpdateTime, cancellationToken);
                if (result.Result != AccessRequestUpdateResult.Conflict) {
                    return result is { Result: AccessRequestUpdateResult.Updated, UpdateTime: { } updateTime } && IsCurrent(completed, revision)
                        ? new StoredAccessRequest(completed, updateTime)
                        : null;
                }
            } catch (GoogleUnavailableException exception) {
                failure = exception.Category;
            }
        }

        logger.LogWarning("Access request {AccessRequestId}: e-mail result could not be recorded ({FailureCategory})", id, failure);
        return null;
    }

    private static bool IsCurrent(AccessRequestRecord request, int revision) =>
        revision >= 0 && request.Decision is not null && request.History.Count == revision + 1;
}
