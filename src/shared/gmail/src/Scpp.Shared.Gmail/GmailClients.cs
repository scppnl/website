namespace Scpp.Shared.Gmail;

/// <summary>The names of the HTTP clients that <see cref="GmailServiceCollectionExtensions.AddGmail"/> registers, so a test can replace Google.</summary>
public static class GmailClients
{
    /// <summary>The client that exchanges the refresh token for an access token.</summary>
    public const string OAuth = "gmail-oauth";

    /// <summary>The client that sends the message.</summary>
    public const string Send = "gmail-send";
}
