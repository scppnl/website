using System.Text.Json.Serialization;

namespace Scpp.Shared.GoogleGroups;

internal sealed class GroupResponse
{
    [JsonPropertyName("labels")]
    public Dictionary<string, string>? Labels { get; init; }
}
