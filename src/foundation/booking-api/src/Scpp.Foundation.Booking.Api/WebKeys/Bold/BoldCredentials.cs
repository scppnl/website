using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Scpp.Foundation.Booking.Api.Serialization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>The Bold API key (key id and secret), as kept in Secret Manager. Never printed: it is a class and has no text form.</summary>
internal sealed class BoldCredentials
{
    [JsonPropertyName("key_id")]
    public string? KeyId { get; init; }

    [JsonPropertyName("secret")]
    public string? Secret { get; init; }

    /// <summary>
    /// Reads the key from its JSON. When the JSON is missing, malformed or incomplete, the exception carries only
    /// <paramref name="error"/>: never the JSON, a field of it or the parser's message, because they are secrets.
    /// </summary>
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

    /// <summary>HTTP Basic with the key id and the secret, which is how Bold takes an API key.</summary>
    internal AuthenticationHeaderValue Authorization() =>
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{KeyId}:{Secret}")));
}
