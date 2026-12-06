using Scpp.Shared.Contact.Infrastructure.Email;
using Scpp.Shared.Gmail;

namespace Scpp.Shared.Contact.Api.Configuration;

internal static class ContactEmailConfiguration
{
    internal static ContactEmailSettings Load(IConfiguration configuration)
    {
        const string error = "Configure ContactEmail:From, ContactEmail:FoundationTo, ContactEmail:AssociationTo and CONTACT_GMAIL_OAUTH_JSON (client_id, client_secret, refresh_token).";
        var from = configuration["ContactEmail:From"];
        var foundationTo = configuration["ContactEmail:FoundationTo"];
        var associationTo = configuration["ContactEmail:AssociationTo"];
        // Never includes the secret JSON or a parsing exception in startup logs.
        var credentials = GmailCredentials.Load(configuration["CONTACT_GMAIL_OAUTH_JSON"], error);
        if (!MailboxAddress.IsValid(from) || !MailboxAddress.IsValid(foundationTo) || !MailboxAddress.IsValid(associationTo)) {
            throw new InvalidOperationException(error);
        }

        return new(from!, foundationTo!, associationTo!, credentials);
    }
}
