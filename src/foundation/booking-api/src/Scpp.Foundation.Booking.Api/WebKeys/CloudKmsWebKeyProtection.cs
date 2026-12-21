using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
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
        (await TransformAsync("encrypt", new KmsEncryptRequest
        {
            Plaintext = Encode(url), AdditionalAuthenticatedData = Encode(reference),
        }, BookingJsonContext.Default.KmsEncryptRequest, BookingJsonContext.Default.KmsEncryptResponse, cancellationToken))?.Ciphertext;

    public async Task<string?> DecryptAsync(string reference, string ciphertext, CancellationToken cancellationToken)
    {
        var response = await TransformAsync("decrypt", new KmsDecryptRequest
        {
            Ciphertext = ciphertext, AdditionalAuthenticatedData = Encode(reference),
        }, BookingJsonContext.Default.KmsDecryptRequest, BookingJsonContext.Default.KmsDecryptResponse, cancellationToken);
        if (response?.Plaintext is not { } plaintext) {
            return null;
        }

        try {
            return Encoding.UTF8.GetString(Convert.FromBase64String(plaintext));
        } catch (FormatException) {
            return null;
        }
    }

    private async Task<TResponse?> TransformAsync<TRequest, TResponse>(string operation, TRequest body,
        JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
        where TResponse : class
    {
        if (key is null) {
            logger.LogWarning("A Cloud KMS CryptoKey is required for reservation WebKeys");
            return null;
        }

        try {
            using var client = clients.CreateClient(RestClient);
            using var request = new HttpRequestMessage(HttpMethod.Post, $"https://cloudkms.googleapis.com/v1/{key}:{operation}")
            {
                Content = JsonContent.Create(body, requestType),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetAsync(cancellationToken));
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode) {
                return await response.Content.ReadFromJsonAsync(responseType, cancellationToken);
            }

            await LogFailureAsync(operation, response, cancellationToken);
            return null;
        } catch (Exception exception) when (exception is HttpRequestException or MetadataTokenException or JsonException ||
                                            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested) {
            // The provider's exception may contain request details. Log the operation only.
        }

        logger.LogWarning("Cloud KMS {Operation} could not be completed", operation);
        return null;
    }

    /// <summary>
    /// Logs the status and, when Google's error body can be read, its error status and the names of the violated fields. The
    /// message and descriptions are never logged: Google can echo the request, whose plaintext is the WebKey link.
    /// </summary>
    private async Task LogFailureAsync(string operation, HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        KmsError? error = null;
        try {
            error = (await response.Content.ReadFromJsonAsync(BookingJsonContext.Default.KmsErrorResponse, cancellationToken))?.Error;
        } catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException) {
            // An unreadable body only means the shorter message below.
        }

        if (error?.Status is not { Length: > 0 } errorStatus) {
            logger.LogWarning("Cloud KMS {Operation} returned status {Status}", operation, status);
            return;
        }

        var fields = string.Join(',', (error.Details ?? [])
            .SelectMany(detail => detail.FieldViolations ?? [])
            .Select(violation => violation.Field)
            .Where(IsFieldName)
            .Distinct());
        logger.LogWarning("Cloud KMS {Operation} returned status {Status} ({ErrorStatus}; fields {Fields})",
            operation, status, SafeToken(errorStatus), fields);
    }

    private static bool IsFieldName([NotNullWhen(true)] string? field) =>
        field is { Length: > 0 and <= 100 } && field.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '.' or '[' or ']');

    private static string SafeToken(string status) =>
        status.Length <= 40 && status.All(character => char.IsAsciiLetterOrDigit(character) || character == '_') ? status : "UNKNOWN";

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
