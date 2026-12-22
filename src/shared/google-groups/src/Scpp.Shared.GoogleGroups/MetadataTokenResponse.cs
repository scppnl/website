using System.Text.Json.Serialization;

namespace Scpp.Shared.GoogleGroups;

internal sealed class MetadataTokenResponse
{
    [JsonPropertyName("access_token")]
    public string? AccessToken { get; init; }

    [JsonPropertyName("expires_in")]
    public int ExpiresIn { get; init; }
}
