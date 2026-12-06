using Microsoft.Extensions.Logging;
using Scpp.Shared.Contact.Domain.Models;
using Scpp.Shared.Gmail;

namespace Scpp.Shared.Contact.Infrastructure.Email;

internal sealed class GmailContactEmailSender(GmailSender sender, ContactEmailSettings settings, TimeProvider clock,
    ILogger<GmailContactEmailSender> logger)
{
    public async Task<bool> SendAsync(ContactSubmission request, CancellationToken cancellationToken)
    {
        var raw = ContactEmailMessage.Create(request, settings, clock.GetUtcNow());
        var result = await sender.SendAsync(raw, cancellationToken);
        if (result.Accepted) {
            logger.LogInformation("Contact email accepted by Gmail ({ProviderMessageId})", result.MessageId);
            return true;
        }

        // Only the sanitized category: provider bodies and exceptions can hold credentials or message data.
        logger.LogWarning("Contact email unavailable ({FailureCategory})", result.FailureCategory);
        return false;
    }
}
