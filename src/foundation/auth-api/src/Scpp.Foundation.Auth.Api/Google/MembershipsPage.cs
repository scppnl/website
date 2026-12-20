using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

internal sealed class MembershipsPage
{
    [JsonPropertyName("memberships")]
    public List<GroupMember>? Memberships { get; init; }

    [JsonPropertyName("nextPageToken")]
    public string? NextPageToken { get; init; }
}
