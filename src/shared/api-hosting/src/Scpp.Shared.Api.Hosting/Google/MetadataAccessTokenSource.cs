using System.Net.Http.Json;
using System.Text.Json;
using Scpp.Shared.Api.Hosting.Serialization;

namespace Scpp.Shared.Api.Hosting.Google;

/// <summary>
/// Gets access tokens for the Cloud Run service account from the metadata server. A token is reused until shortly before it
/// expires. There is no key file to store or rotate.
/// </summary>
public sealed class MetadataAccessTokenSource(HttpClient client, string scope, TimeProvider clock)
{
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile CachedAccessToken? cached;

    public async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        if (Current() is { } token) {
            return token;
        }

        await gate.WaitAsync(cancellationToken);
        try {
            return Current() ?? await FetchAsync(cancellationToken);
        } finally {
            gate.Release();
        }
    }

    private string? Current() => cached is { } token && clock.GetUtcNow() < token.ValidUntil ? token.Value : null;

    private async Task<string> FetchAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{GoogleMetadata.TokenUrl}?scopes={Uri.EscapeDataString(scope)}");
        request.Headers.Add("Metadata-Flavor", "Google");

        try {
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) {
                throw new MetadataTokenException("provider-error");
            }

            var token = await response.Content.ReadFromJsonAsync(ApiHostingJsonContext.Default.MetadataTokenResponse, cancellationToken);
            if (string.IsNullOrEmpty(token?.AccessToken) || token.ExpiresIn <= 0) {
                throw new MetadataTokenException("invalid-response");
            }

            cached = new(token.AccessToken, clock.GetUtcNow().AddSeconds(token.ExpiresIn).Subtract(ExpiryMargin));
            return token.AccessToken;
        } catch (HttpRequestException exception) {
            throw new MetadataTokenException("network", exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            throw new MetadataTokenException("timeout", exception);
        } catch (JsonException exception) {
            throw new MetadataTokenException("invalid-response", exception);
        }
    }
}
