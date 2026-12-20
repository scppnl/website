using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

internal sealed class GroupLookupResponse
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }
}
