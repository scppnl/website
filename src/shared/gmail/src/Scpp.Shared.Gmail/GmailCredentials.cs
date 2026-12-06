using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scpp.Shared.Gmail;

/// <summary>The OAuth client and the refresh token of the mailbox that sends, as kept in Secret Manager.</summary>
public sealed class GmailCredentials
{
    [JsonPropertyName("client_id")]
    public string? ClientId { get; init; }

    [JsonPropertyName("client_secret")]
    public string? ClientSecret { get; init; }

    [JsonPropertyName("refresh_token")]
    public string? RefreshToken { get; init; }

    /// <summary>
    /// Reads the credentials from their JSON. When the JSON is missing, malformed or incomplete, the exception carries only
    /// <paramref name="error"/>: never the JSON, a field of it or the parser's message, because they are secrets.
    /// </summary>
    public static GmailCredentials Load(string? json, string error)
    {
        GmailCredentials? credentials;
        try {
            credentials = JsonSerializer.Deserialize(json ?? "null", GmailJsonContext.Default.GmailCredentials);
        } catch (JsonException) {
            throw new InvalidOperationException(error);
        }

        if (credentials is null || string.IsNullOrWhiteSpace(credentials.ClientId) ||
            string.IsNullOrWhiteSpace(credentials.ClientSecret) || string.IsNullOrWhiteSpace(credentials.RefreshToken)) {
            throw new InvalidOperationException(error);
        }

        return credentials;
    }
}
