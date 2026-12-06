using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>One direct member of a group: a user or another group.</summary>
internal sealed class GroupMember
{
    [JsonPropertyName("preferredMemberKey")]
    public EntityKey? PreferredMemberKey { get; init; }

    [JsonPropertyName("type")]
    public string? Type { get; init; }
}
