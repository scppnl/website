using System.Text.Json.Serialization;

namespace Scpp.Shared.GoogleGroups;

internal sealed class EntityKey
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }
}
