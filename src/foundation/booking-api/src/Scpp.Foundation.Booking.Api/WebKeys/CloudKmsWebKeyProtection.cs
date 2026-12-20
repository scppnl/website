using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Shared.Api.Hosting.Google;

namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed class CloudKmsWebKeyProtection(
    IHttpClientFactory clients,
    IConfiguration config,
    TimeProvider clock,
    ILogger<CloudKmsWebKeyProtection> logger) : IWebKeyProtection
{
    internal const string RestClient = "booking-web-key-kms";
    internal const string MetadataClient = "booking-web-key-metadata";
    private readonly MetadataAccessTokenSource tokens = new(clients.CreateClient(MetadataClient),
        "https://www.googleapis.com/auth/cloud-platform", clock);
    private readonly string? key = ValidKey(config["Booking:WebKeys:KmsKey"]);

    public async Task<string?> EncryptAsync(string reference, string url, CancellationToken cancellationToken) =>
        (await TransformAsync("encrypt", new()
        {
            Plaintext = Encode(url), AdditionalAuthenticatedData = Encode(reference),
        }, cancellationToken))?.Ciphertext;

    public async Task<string?> DecryptAsync(string reference, string ciphertext, CancellationToken cancellationToken)
    {
        var response = await TransformAsync("decrypt", new()
        {
            Ciphertext = ciphertext, AdditionalAuthenticatedData = Encode(reference),
        }, cancellationToken);
        if (response?.Plaintext is not { } plaintext) {
            return null;
        }

        try {
            return Encoding.UTF8.GetString(Convert.FromBase64String(plaintext));
        } catch (FormatException) {
            return null;
        }
    }

    private async Task<WebKeyCryptogram?> TransformAsync(string operation, WebKeyCryptogram body, CancellationToken cancellationToken)
    {
        if (key is null) {
            logger.LogWarning("A Cloud KMS CryptoKey is required for reservation WebKeys");
            return null;
        }

        try {
            using var client = clients.CreateClient(RestClient);
            using var request = new HttpRequestMessage(HttpMethod.Post, $"https://cloudkms.googleapis.com/v1/{key}:{operation}")
            {
                Content = JsonContent.Create(body, BookingJsonContext.Default.WebKeyCryptogram),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetAsync(cancellationToken));
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode) {
                return await response.Content.ReadFromJsonAsync(BookingJsonContext.Default.WebKeyCryptogram, cancellationToken);
            }

            logger.LogWarning("Cloud KMS {Operation} returned status {Status}", operation, (int)response.StatusCode);
            return null;
        } catch (Exception exception) when (exception is HttpRequestException or MetadataTokenException or JsonException ||
                                            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested) {
            // The provider's exception may contain request details. Log the operation only.
        }

        logger.LogWarning("Cloud KMS {Operation} could not be completed", operation);
        return null;
    }

    private static string Encode(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    internal static string? ValidKey(string? value)
    {
        var parts = value?.Split('/');
        return parts is ["projects", _, "locations", _, "keyRings", _, "cryptoKeys", _] &&
               parts.All(part => part.Length > 0 && part.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
            ? value
            : null;
    }
}
