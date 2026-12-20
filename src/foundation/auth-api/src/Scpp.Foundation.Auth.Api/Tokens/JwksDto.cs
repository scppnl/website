namespace Scpp.Foundation.Auth.Api.Tokens;

internal sealed class JwksDto
{
    public required IReadOnlyList<JwkDto> Keys { get; init; }
}
