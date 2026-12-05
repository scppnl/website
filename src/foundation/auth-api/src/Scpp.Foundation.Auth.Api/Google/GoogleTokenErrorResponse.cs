using System.Text.Json.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>The part of Google's token error response that is read: the OAuth error code. The description is ignored.</summary>
internal sealed class GoogleTokenErrorResponse
{
    [JsonPropertyName("error")]
    public string? Error { get; init; }
}
