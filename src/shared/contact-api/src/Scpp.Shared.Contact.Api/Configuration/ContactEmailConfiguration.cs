using Scpp.Shared.Contact.Infrastructure.Email;
using Scpp.Shared.Gmail;

namespace Scpp.Shared.Contact.Api.Configuration;

internal static class ContactEmailConfiguration
{
    internal static ContactEmailSettings Load(IConfiguration configuration)
    {
        const string error = "Configure ContactEmail:FoundationFrom, ContactEmail:AssociationFrom, ContactEmail:FoundationTo, ContactEmail:AssociationTo and CONTACT_GMAIL_OAUTH_JSON (client_id, client_secret, refresh_token).";
        var foundationFrom = configuration["ContactEmail:FoundationFrom"];
        var associationFrom = configuration["ContactEmail:AssociationFrom"];
        var foundationTo = configuration["ContactEmail:FoundationTo"];
        var associationTo = configuration["ContactEmail:AssociationTo"];
        // Never includes the secret JSON or a parsing exception in startup logs.
        var credentials = GmailCredentials.Load(configuration["CONTACT_GMAIL_OAUTH_JSON"], error);
        if (!MailboxAddress.IsValid(foundationFrom) || !MailboxAddress.IsValid(associationFrom) ||
            !MailboxAddress.IsValid(foundationTo) || !MailboxAddress.IsValid(associationTo)) {
            throw new InvalidOperationException(error);
        }

        return new(foundationFrom!, associationFrom!, foundationTo!, associationTo!, credentials);
    }
}
