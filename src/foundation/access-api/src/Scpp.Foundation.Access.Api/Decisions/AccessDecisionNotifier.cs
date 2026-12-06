using Scpp.Foundation.Access.Api.Email;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Decisions;

/// <summary>
/// Tells the requester about a decision that is stored, and records that it did. The decision stands whatever happens to the
/// mail: a mail that fails leaves <c>notified</c> false, which the manager sees and a repeated <c>PUT</c> can try again.
/// </summary>
internal sealed class AccessDecisionNotifier(IAccessRequestStore store, IAccessRequestEmailSender sender, ILogger<AccessDecisionNotifier> logger)
{
    /// <summary>How often recording is tried again when another manager changed the request in between.</summary>
    private const int Attempts = 3;

    /// <summary>
    /// Mails the requester the decision of <paramref name="decided"/>, unless they were mailed it already, and stores that they were.
    /// Returns the request as it is now: <c>notified</c> is true exactly when Gmail accepted the mail.
    /// </summary>
    internal async Task<AccessRequestRecord> NotifyAsync(AccessRequestRecord decided, CancellationToken cancellationToken)
    {
        if (decided.Decision is not { Notified: false } sent || !await sender.SendDecisionAsync(decided, cancellationToken)) {
            return decided;
        }

        // The mail is out: say so, whatever becomes of recording it.
        await RecordAsync(decided.Id, sent);
        return AccessRequestDecisions.MarkNotified(decided, sent) ?? decided;
    }

    /// <summary>
    /// Stores <c>notified</c> on the decision that was mailed, if that is still the decision. Nobody waits for this to succeed, and
    /// it is not cancelled with the caller: the mail went out, so the record should too.
    /// </summary>
    private async Task RecordAsync(string id, AccessRequestDecisionRecord sent)
    {
        try {
            for (var attempt = 1; attempt <= Attempts; attempt++) {
                if (await store.GetAsync(id, CancellationToken.None) is not { } stored || stored.Request.Decision is { Notified: true }) {
                    return;
                }

                if (AccessRequestDecisions.MarkNotified(stored.Request, sent) is not { } marked) {
                    logger.LogWarning("Access request {AccessRequestId}: the decision changed while its e-mail was sent", id);
                    return;
                }

                if (await store.UpdateAsync(marked, stored.UpdateTime, CancellationToken.None) != AccessRequestUpdateResult.Conflict) {
                    return;
                }
            }

            logger.LogWarning("Access request {AccessRequestId}: the e-mail was sent but could not be recorded, others kept changing the request", id);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access request {AccessRequestId}: the e-mail was sent but could not be recorded: {FailureCategory}", id, exception.Category);
        }
    }
}
