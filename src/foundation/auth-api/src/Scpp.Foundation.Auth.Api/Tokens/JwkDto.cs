using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Tokens;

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
