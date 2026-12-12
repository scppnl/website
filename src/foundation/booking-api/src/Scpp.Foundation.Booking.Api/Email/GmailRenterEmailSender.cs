using Scpp.Foundation.Booking.Api.Configuration;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api.Email;

internal sealed class GmailRenterEmailSender(GmailSender sender, BookingEmailSettings settings, TimeProvider clock,
    ILogger<GmailRenterEmailSender> logger) : IRenterEmailSender
{
    public async Task<bool> SendAsync(RenterEmail email, CancellationToken cancellationToken)
    {
        string raw;
        try {
            raw = RenterEmailMessage.Create(email, settings, clock.GetUtcNow());
        } catch (ArgumentException exception) {
            logger.LogWarning(exception, "Renter email for booking {BookingId} not sent: the stored address is not a valid mailbox", email.Booking.Id);
            return false;
        }

        var result = await sender.SendAsync(raw, cancellationToken);
        if (result.Accepted) {
            logger.LogInformation("Renter email for booking {BookingId} accepted by Gmail ({ProviderMessageId})", email.Booking.Id, result.MessageId);
            return true;
        }

        // Only the sanitized category: provider bodies and exceptions can hold credentials or message data.
        logger.LogWarning("Renter email for booking {BookingId} unavailable ({FailureCategory})", email.Booking.Id, result.FailureCategory);
        return false;
    }
}
