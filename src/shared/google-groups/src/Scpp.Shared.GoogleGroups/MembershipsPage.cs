using System.Text.Json.Serialization;

namespace Scpp.Shared.GoogleGroups;

internal sealed class MembershipsPage
{
    [JsonPropertyName("memberships")]
    public List<GroupMember>? Memberships { get; init; }

    [JsonPropertyName("nextPageToken")]
    public string? NextPageToken { get; init; }
}
