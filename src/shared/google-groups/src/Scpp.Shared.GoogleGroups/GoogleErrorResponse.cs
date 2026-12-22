using System.Text.Json.Serialization;

namespace Scpp.Shared.GoogleGroups;

internal sealed class GoogleErrorResponse
{
    [JsonPropertyName("error")]
    public GoogleErrorDetail? Error { get; init; }
}
