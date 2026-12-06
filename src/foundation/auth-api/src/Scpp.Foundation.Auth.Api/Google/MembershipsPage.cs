using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>One page of the Cloud Identity <c>memberships.list</c> answer.</summary>
internal sealed class MembershipsPage
{
    [JsonPropertyName("memberships")]
    public List<GroupMember>? Memberships { get; init; }

    [JsonPropertyName("nextPageToken")]
    public string? NextPageToken { get; init; }
}
