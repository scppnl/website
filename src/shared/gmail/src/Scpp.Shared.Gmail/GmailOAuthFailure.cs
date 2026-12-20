namespace Scpp.Shared.Gmail;

internal static class GmailOAuthFailure
{
    internal const string Rejected = "oauth-rejected";

    /// <summary>Only codes on this list reach a category, so a provider cannot put its own text in a log.</summary>
    internal static string Categorize(string? error) => error switch {
        // The refresh token is expired or revoked, or was issued to another client.
        "invalid_grant" => "oauth-rejected-invalid-grant",
        // The OAuth client does not exist or its secret is wrong.
        "invalid_client" => "oauth-rejected-invalid-client",
        "unauthorized_client" => "oauth-rejected-unauthorized-client",
        _ => Rejected
    };
}
