using Scpp.Shared.Gmail;

namespace Scpp.Shared.Contact.Infrastructure.Email;

internal sealed record ContactEmailSettings(
    string FoundationFrom, string AssociationFrom, string FoundationTo, string AssociationTo, GmailCredentials Credentials)
{
    /// <summary>The mailbox the mail is sent from. Gmail sends as the authorized mailbox, so every other sender must be a
    /// verified "Send mail as" alias of it; otherwise Gmail quietly sends from the authorized mailbox instead.</summary>
    internal string Sender(string source) => source switch
    {
        "foundation" => FoundationFrom,
        "association" => AssociationFrom,
        _ => throw new ArgumentException("Unknown contact source.", nameof(source))
    };

    internal string Recipient(string source) => source switch
    {
        "foundation" => FoundationTo,
        "association" => AssociationTo,
        _ => throw new ArgumentException("Unknown contact source.", nameof(source))
    };
}
