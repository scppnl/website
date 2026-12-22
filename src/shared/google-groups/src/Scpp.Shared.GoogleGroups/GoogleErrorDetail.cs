using System.Text.Json.Serialization;

namespace Scpp.Shared.GoogleGroups;

internal sealed class GoogleErrorDetail
{
    [JsonPropertyName("status")]
    public string? Status { get; init; }
}
