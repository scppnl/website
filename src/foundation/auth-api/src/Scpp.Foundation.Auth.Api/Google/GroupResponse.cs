using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

internal sealed class GroupResponse
{
    [JsonPropertyName("labels")]
    public Dictionary<string, string>? Labels { get; init; }
}
