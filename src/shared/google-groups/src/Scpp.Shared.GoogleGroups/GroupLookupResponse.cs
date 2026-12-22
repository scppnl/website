using System.Text.Json.Serialization;

namespace Scpp.Shared.GoogleGroups;

internal sealed class GroupLookupResponse
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }
}
