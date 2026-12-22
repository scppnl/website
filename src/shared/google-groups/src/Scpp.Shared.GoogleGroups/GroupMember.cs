using System.Text.Json.Serialization;

namespace Scpp.Shared.GoogleGroups;

internal sealed class GroupMember
{
    [JsonPropertyName("preferredMemberKey")]
    public EntityKey? PreferredMemberKey { get; init; }

    [JsonPropertyName("type")]
    public string? Type { get; init; }
}
