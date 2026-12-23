using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>
/// Sends the messages through Gmail as the access mailbox. It logs the request id, the kind of mail and Gmail's message id or a
/// failure category, and nothing about the people or the texts.
/// </summary>
internal sealed class GmailAccessRequestEmailSender(
    GmailSender sender, AccessEmailSettings settings, TimeProvider clock, ILogger<GmailAccessRequestEmailSender> logger) : IAccessRequestEmailSender
{
    public Task<AccessEmailDelivery> SendDecisionAsync(AccessRequestRecord request, CancellationToken cancellationToken) =>
        SendAsync(request.Id, "decision", AccessRequestEmails.Decision(request, settings), cancellationToken);

    public Task<AccessEmailDelivery> SendSubmittedAsync(AccessRequestRecord request, CancellationToken cancellationToken) =>
        SendAsync(request.Id, "submitted", AccessRequestEmails.Submitted(request, settings), cancellationToken);

    public Task<AccessEmailDelivery> SendApprovedAutomaticallyAsync(AccessRequestRecord request, CancellationToken cancellationToken) =>
        SendAsync(request.Id, "approved-automatically", AccessRequestEmails.ApprovedAutomatically(request, settings), cancellationToken);

    public Task<AccessEmailDelivery> SendLockAccessFailedAsync(AccessRequestRecord request, CancellationToken cancellationToken) =>
        SendAsync(request.Id, "lock-access-failed", AccessRequestEmails.LockAccessFailed(request, settings), cancellationToken);

    private async Task<AccessEmailDelivery> SendAsync(string requestId, string kind, GmailMessage message, CancellationToken cancellationToken)
    {
        // The requester's address comes from their sign-in token: a person who cannot be written to is not an error of the API.
        if (!MailboxAddress.IsValid(message.To)) {
            logger.LogWarning("Access request {AccessRequestId} {EmailKind} email unavailable ({FailureCategory})", requestId, kind, "invalid-recipient");
            return AccessEmailDelivery.Failed;
        }

        var result = await sender.SendAsync(GmailRawMessage.Create(message, clock.GetUtcNow()), cancellationToken);
        if (result.Accepted) {
            logger.LogInformation("Access request {AccessRequestId} {EmailKind} email accepted by Gmail ({ProviderMessageId})", requestId, kind, result.MessageId);
            return AccessEmailDelivery.Accepted;
        }

        logger.LogWarning("Access request {AccessRequestId} {EmailKind} email unavailable ({FailureCategory})", requestId, kind, result.FailureCategory);
        return result.SafeToRetry ? AccessEmailDelivery.Failed : AccessEmailDelivery.Unconfirmed;
    }
}
