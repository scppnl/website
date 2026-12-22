using System.Net.Http.Json;
using System.Text.Json;

namespace Scpp.Shared.GoogleGroups;

/// <summary>There is no key file to store or rotate.</summary>
internal sealed class MetadataTokenSource(IHttpClientFactory clients, TimeProvider clock)
{
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile CachedAccessToken? cached;

    internal async Task<string> GetAsync(CancellationToken cancellationToken)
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
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{GoogleGroupsEndpoints.MetadataToken}?scopes={Uri.EscapeDataString(GoogleGroupsEndpoints.GroupsScope)}");
        request.Headers.Add("Metadata-Flavor", "Google");

        try {
            using var client = clients.CreateClient(GoogleGroupsClients.Cloud);
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) {
                throw new GoogleGroupsException(GoogleGroupsOperation.MetadataToken, (int)response.StatusCode, null);
            }

            var token = await response.Content.ReadFromJsonAsync(GoogleGroupsJsonContext.Default.MetadataTokenResponse, cancellationToken);
            if (string.IsNullOrEmpty(token?.AccessToken) || token.ExpiresIn <= 0) {
                throw new GoogleGroupsException(GoogleGroupsFailureCategory.InvalidResponse, GoogleGroupsOperation.MetadataToken);
            }

            cached = new(token.AccessToken, clock.GetUtcNow().AddSeconds(token.ExpiresIn).Subtract(ExpiryMargin));
            return token.AccessToken;
        } catch (HttpRequestException exception) {
            throw new GoogleGroupsException(GoogleGroupsFailureCategory.Network, GoogleGroupsOperation.MetadataToken, exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            throw new GoogleGroupsException(GoogleGroupsFailureCategory.Timeout, GoogleGroupsOperation.MetadataToken, exception);
        } catch (JsonException exception) {
            throw new GoogleGroupsException(GoogleGroupsFailureCategory.InvalidResponse, GoogleGroupsOperation.MetadataToken, exception);
        }
    }
}
