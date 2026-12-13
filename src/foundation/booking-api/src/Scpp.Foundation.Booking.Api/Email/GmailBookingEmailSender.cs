using Scpp.Foundation.Booking.Api.Configuration;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api.Email;

internal sealed class GmailBookingEmailSender(GmailSender sender, BookingEmailSettings settings, TimeProvider clock,
    ILogger<GmailBookingEmailSender> logger) : IBookingEmailSender
{
    public async Task<bool> SendAsync(BookingRequestDto request, string bookingId, CancellationToken cancellationToken)
    {
        var raw = BookingEmailMessage.Create(request, bookingId, settings, clock.GetUtcNow());
        var result = await sender.SendAsync(raw, cancellationToken);
        if (result.Accepted) {
            logger.LogInformation("Booking email accepted by Gmail ({ProviderMessageId})", result.MessageId);
            return true;
        }

        // Only the sanitized category: provider bodies and exceptions can hold credentials or message data.
        logger.LogWarning("Booking email unavailable ({FailureCategory})", result.FailureCategory);
        return false;
    }
}
