using System.Net.Http.Json;
using System.Text.Json;

namespace Scpp.Shared.Gmail;

/// <summary>
/// Exchanges the refresh token for an access token and keeps that token until shortly before it expires. One instance serves
/// every sender in the process, so concurrent messages cause one refresh.
/// </summary>
public sealed class GmailTokenProvider(IHttpClientFactory clients, GmailCredentials credentials, TimeProvider clock) : IDisposable
{
    private readonly SemaphoreSlim refreshLock = new(1, 1);
    private string? accessToken;
    private DateTimeOffset refreshAt;

    internal async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        await refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (accessToken is not null && clock.GetUtcNow() < refreshAt) {
                return accessToken;
            }

            return await RefreshAsync(cancellationToken);
        }
        finally { refreshLock.Release(); }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S1075:URIs should not be hardcoded",
        Justification = "Google OAuth uses this fixed protocol endpoint; it is not deployment configuration.")]
    private async Task<string> RefreshAsync(CancellationToken cancellationToken)
    {
        using var client = clients.CreateClient(GmailClients.OAuth);
        using var body = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = credentials.ClientId!,
            ["client_secret"] = credentials.ClientSecret!,
            ["refresh_token"] = credentials.RefreshToken!
        });
        using var response = await client.PostAsync("https://oauth2.googleapis.com/token", body, cancellationToken);
        if (!response.IsSuccessStatusCode) {
            throw new GmailDeliveryException(await ReadFailureCategoryAsync(response, cancellationToken));
        }

        var token = await response.Content.ReadFromJsonAsync(GmailJsonContext.Default.GmailTokenResponse, cancellationToken);
        if (string.IsNullOrWhiteSpace(token?.AccessToken) || token.AccessToken.Any(character => char.IsControl(character) || char.IsWhiteSpace(character)) ||
            token.ExpiresIn is <= 60 or > 86400 || !string.Equals(token.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase)) {
            throw new GmailDeliveryException("oauth-invalid-response");
        }

        accessToken = token.AccessToken;
        refreshAt = clock.GetUtcNow().AddSeconds(token.ExpiresIn - 60);
        return accessToken;
    }

    private static async Task<string> ReadFailureCategoryAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try {
            var failure = await response.Content.ReadFromJsonAsync(GmailJsonContext.Default.GmailTokenErrorResponse, cancellationToken);
            return GmailOAuthFailure.Categorize(failure?.Error);
        } catch (Exception exception) when (exception is JsonException or NotSupportedException) {
            // An unreadable body (not JSON, or another content type) is still a refusal; the category just cannot say why.
            return GmailOAuthFailure.Rejected;
        }
    }

    internal async Task InvalidateAsync(string rejectedToken, CancellationToken cancellationToken)
    {
        await refreshLock.WaitAsync(cancellationToken);
        try
        {
            // A delayed 401 must not evict a newer token refreshed by another request.
            if (string.Equals(accessToken, rejectedToken, StringComparison.Ordinal)) {
                accessToken = null;
            }
        }
        finally { refreshLock.Release(); }
    }

    public void Dispose() => refreshLock.Dispose();
}
