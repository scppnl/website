using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>A Cloud Identity group; only its labels are read.</summary>
internal sealed class GroupResponse
{
    [JsonPropertyName("labels")]
    public Dictionary<string, string>? Labels { get; init; }
}
