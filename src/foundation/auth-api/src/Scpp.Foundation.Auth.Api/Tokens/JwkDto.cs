using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Tokens;

/// <summary>The public half of one signing key, as a JSON Web Key (RFC 7517, RFC 7518 section 6.2).</summary>
internal sealed class JwkDto
{
    public required string Kty { get; init; }
    public required string Crv { get; init; }
    public required string Use { get; init; }
    public required string Alg { get; init; }
    public required string Kid { get; init; }

    [JsonPropertyName("x")]
    public required string XCoordinate { get; init; }

    [JsonPropertyName("y")]
    public required string YCoordinate { get; init; }
}
