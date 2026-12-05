using System.Net;
using System.Text.Json;
using Scpp.Foundation.Auth.Api.Configuration;
using Scpp.Foundation.Auth.Api.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

internal sealed class GoogleOidcClient(HttpClient client, AuthSettings settings, ILogger<GoogleOidcClient> logger)
{
    /// <summary>Exchanges the authorization code. Returns null when Google rejects the code.</summary>
    internal async Task<string?> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, GoogleEndpoints.Token)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["code"] = code,
                ["client_id"] = settings.ClientId,
                ["client_secret"] = settings.ClientSecret,
                ["redirect_uri"] = settings.CallbackUri.AbsoluteUri,
                ["grant_type"] = "authorization_code",
                ["code_verifier"] = codeVerifier,
            }),
        };

        try {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized) {
                var rejection = await ReadRejectionAsync(response, cancellationToken);
                logger.LogWarning("Google token exchange rejected with {TokenRejection} ({StatusCode})", rejection, (int)response.StatusCode);
                return null;
            }

            if (!response.IsSuccessStatusCode) {
                throw new GoogleUnavailableException(GoogleFailureCategory.ProviderError);
            }

            var token = await response.Content.ReadFromJsonAsync(AuthJsonContext.Default.GoogleTokenResponse, cancellationToken);
            return string.IsNullOrEmpty(token?.IdToken)
                ? throw new GoogleUnavailableException(GoogleFailureCategory.InvalidResponse)
                : token.IdToken;
        } catch (HttpRequestException exception) {
            throw new GoogleUnavailableException(GoogleFailureCategory.Network, exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            throw new GoogleUnavailableException(GoogleFailureCategory.Timeout, exception);
        } catch (JsonException exception) {
            throw new GoogleUnavailableException(GoogleFailureCategory.InvalidResponse, exception);
        }
    }

    /// <summary>Maps Google's OAuth error code to a fixed set of values; a body that is not the expected JSON is <see cref="TokenRejection.Other"/>.</summary>
    private static async Task<TokenRejection> ReadRejectionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        GoogleTokenErrorResponse? body;
        try {
            body = await response.Content.ReadFromJsonAsync(AuthJsonContext.Default.GoogleTokenErrorResponse, cancellationToken);
        } catch (Exception exception) when (exception is JsonException or NotSupportedException) {
            return TokenRejection.Other;
        }

        return body?.Error switch
        {
            "invalid_client" => TokenRejection.InvalidClient,
            "invalid_grant" => TokenRejection.InvalidGrant,
            "redirect_uri_mismatch" => TokenRejection.RedirectUriMismatch,
            "unauthorized_client" => TokenRejection.UnauthorizedClient,
            "invalid_request" => TokenRejection.InvalidRequest,
            _ => TokenRejection.Other,
        };
    }
}
