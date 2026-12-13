using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api.Configuration;

internal sealed class BookingEmailSettings(string from, string to, Uri manageUrl, GmailCredentials credentials)
{
    /// <summary>The name mail programs show for the sender, so a mail from the noreply address does not show as "noreply".</summary>
    internal const string FromName = "Blokhut De Wildert";

    internal string From { get; } = from;
    internal string To { get; } = to;

    /// <summary>The page where the rental team manages reservations: mails to the team link to one reservation below it.</summary>
    internal Uri ManageUrl { get; } = manageUrl;

    /// <summary>The page of one reservation on the manager page: <see cref="ManageUrl"/> and the id as one more path segment.</summary>
    internal Uri ReservationUrl(string id) =>
        new UriBuilder(ManageUrl) { Path = $"{ManageUrl.AbsolutePath.TrimEnd('/')}/{Uri.EscapeDataString(id)}", Query = string.Empty }.Uri;

    internal GmailCredentials Credentials { get; } = credentials;

    internal static BookingEmailSettings Load(IConfiguration configuration)
    {
        const string error = "Configure BookingEmail:From, BookingEmail:To, BookingEmail:ManageUrl (an https URL) and BOOKING_GMAIL_OAUTH_JSON (client_id, client_secret, refresh_token).";
        var from = configuration["BookingEmail:From"];
        var to = configuration["BookingEmail:To"];
        // Never includes the secret JSON or a parsing exception in startup logs.
        var credentials = GmailCredentials.Load(configuration["BOOKING_GMAIL_OAUTH_JSON"], error);
        if (!MailboxAddress.IsValid(from) || !MailboxAddress.IsValid(to)
            || !Uri.TryCreate(configuration["BookingEmail:ManageUrl"], UriKind.Absolute, out var manageUrl) || manageUrl.Scheme != Uri.UriSchemeHttps) {
            throw new InvalidOperationException(error);
        }

        return new(from!, to!, manageUrl, credentials);
    }
}
