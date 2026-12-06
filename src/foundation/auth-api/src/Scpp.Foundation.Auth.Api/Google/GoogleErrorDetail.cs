using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

internal sealed class GoogleErrorDetail
{
    [JsonPropertyName("status")]
    public string? Status { get; init; }
}
