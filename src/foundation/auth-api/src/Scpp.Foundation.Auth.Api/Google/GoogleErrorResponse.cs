using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>The standard Google error body. Only the status word, such as <c>PERMISSION_DENIED</c>, is read.</summary>
internal sealed class GoogleErrorResponse
{
    [JsonPropertyName("error")]
    public GoogleErrorDetail? Error { get; init; }
}
