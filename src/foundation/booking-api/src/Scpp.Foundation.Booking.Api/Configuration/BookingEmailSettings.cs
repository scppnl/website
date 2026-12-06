using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api.Configuration;

internal sealed class BookingEmailSettings(string from, string to, GmailCredentials credentials)
{
    internal string From { get; } = from;
    internal string To { get; } = to;
    internal GmailCredentials Credentials { get; } = credentials;

    internal static BookingEmailSettings Load(IConfiguration configuration)
    {
        const string error = "Configure BookingEmail:From, BookingEmail:To and BOOKING_GMAIL_OAUTH_JSON (client_id, client_secret, refresh_token).";
        var from = configuration["BookingEmail:From"];
        var to = configuration["BookingEmail:To"];
        // Never includes the secret JSON or a parsing exception in startup logs.
        var credentials = GmailCredentials.Load(configuration["BOOKING_GMAIL_OAUTH_JSON"], error);
        return !MailboxAddress.IsValid(from) || !MailboxAddress.IsValid(to) ? throw new InvalidOperationException(error) : new(from!, to!, credentials);
    }
}
