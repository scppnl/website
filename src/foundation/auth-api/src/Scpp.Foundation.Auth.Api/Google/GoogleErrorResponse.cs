using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

internal sealed class GoogleErrorResponse
{
    [JsonPropertyName("error")]
    public GoogleErrorDetail? Error { get; init; }
}
