using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>The answer of Cloud Identity <c>groups:lookup</c>: the resource name of the group with the given address.</summary>
internal sealed class GroupLookupResponse
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }
}
