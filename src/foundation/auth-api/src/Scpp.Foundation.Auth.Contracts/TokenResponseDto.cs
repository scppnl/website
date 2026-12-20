namespace Scpp.Foundation.Auth.Contracts;

public sealed class TokenResponseDto
{
    public required string AccessToken { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}
