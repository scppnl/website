namespace Scpp.Foundation.Auth.Api.Tokens;

/// <summary>The public signing keys, as returned by <c>GET /auth/jwks</c>.</summary>
internal sealed class JwksDto
{
    public required IReadOnlyList<JwkDto> Keys { get; init; }
}
