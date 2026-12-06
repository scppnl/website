namespace Scpp.Shared.Gmail.UnitTests.Testing;

internal static class Credentials
{
    /// <summary>Values with characters that must be escaped in a form body, to show that they are.</summary>
    internal static GmailCredentials Sample() => new() { ClientId = "client+id", ClientSecret = "secret&", RefreshToken = "refresh/" };
}
