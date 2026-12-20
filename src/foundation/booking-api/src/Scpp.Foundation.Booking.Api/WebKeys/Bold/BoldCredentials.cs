using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Scpp.Foundation.Booking.Api.Serialization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>Never printed: it is a class and has no text form.</summary>
internal sealed class BoldCredentials
{
    [JsonPropertyName("key_id")]
    public string? KeyId { get; init; }

    [JsonPropertyName("secret")]
    public string? Secret { get; init; }

    /// <summary>The exception carries only <paramref name="error"/>: never the JSON, a field of it or the parser's message, because they are secrets.</summary>
    internal static BoldCredentials Load(string? json, string error)
    {
        BoldCredentials? credentials;
        try {
            credentials = JsonSerializer.Deserialize(json ?? "null", BookingJsonContext.Default.BoldCredentials);
        } catch (JsonException) {
            throw new InvalidOperationException(error);
        }

        return credentials is null || string.IsNullOrWhiteSpace(credentials.KeyId) || string.IsNullOrWhiteSpace(credentials.Secret)
            ? throw new InvalidOperationException(error)
            : credentials;
    }

    internal AuthenticationHeaderValue Authorization() =>
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{KeyId}:{Secret}")));
}
