namespace Scpp.Foundation.Auth.Contracts;

/// <summary>An access token for the APIs behind the gateway, as returned by <c>POST /auth/token</c>.</summary>
public sealed class TokenResponseDto
{
    /// <summary>A signed JWT to send as <c>Authorization: Bearer</c>.</summary>
    public required string AccessToken { get; init; }

    /// <summary>When the token stops being accepted. Ask for a new one before then.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }
}
