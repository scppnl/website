using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Scpp.Foundation.Booking.Api.Serialization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>
/// The only part of the Bold API the reservation WebKeys use: list, make and delete shares. It has no way to create a user.
/// </summary>
/// <remarks>
/// A call that is not successful is logged once, where it is found: its method, URL (with the query), its request JSON and Bold's answer,
/// never a header (so never the key). The body of a successful answer is never logged: a made share carries a WebKey that opens a door.
/// </remarks>
internal sealed class BoldClient(IHttpClientFactory clients, BoldWebKeySettings settings, ILogger<BoldClient> logger)
{
    private const int PageSize = 100;
    private const int MaxPages = 20;
    private const string DuplicateExternalId = "DuplicateShareExternalId";

    /// <summary>The JSON a request was sent with, kept on the message so a failure can log it.</summary>
    private static readonly HttpRequestOptionsKey<string> RequestJson = new("Scpp.Bold.RequestJson");

    /// <summary>All shares of the receiver (of any origin; the caller recognizes its own by external id), 100 a page.</summary>
    internal async Task<IReadOnlyList<BoldShare>> ListSharesAsync(CancellationToken cancellationToken)
    {
        var path = $"v2/shares?organizationId={settings.OrganizationId}&userIds={settings.Receiver}";
        var all = new List<BoldShare>();
        for (var page = 0; page < MaxPages; page++) {
            using var message = new HttpRequestMessage(HttpMethod.Get, $"{path}&size={PageSize}&offset={page * PageSize}");
            using var response = await SendAsync(message, cancellationToken);
            EnsureSuccess(message, response, await ReadRefusalAsync(response, cancellationToken));
            var items = await ReadAsync(message, response, BookingJsonContext.Default.BoldShareArray, cancellationToken);
            // JSON can say `null` for the list or for an entry of it: neither is something to guess a share from.
            if (items is null || items.Any(item => item is null)) {
                throw InvalidResponse(message, response);
            }

            all.AddRange(items);
            if (items.Length < PageSize) {
                return all;
            }

            // Bold documents no total, so a full page may be followed by more; do not guess from a partial list.
            if (page == MaxPages - 1) {
                throw InvalidResponse(message, response);
            }
        }

        throw new BoldUnavailableException("invalid-response");
    }

    /// <summary>Makes the share and returns it with its link, or null when a share with this external id already exists.</summary>
    internal async Task<BoldCreateShareResponse?> CreateShareAsync(BoldCreateShareRequest share, CancellationToken cancellationToken)
    {
        var requestJson = JsonSerializer.Serialize(share, BookingJsonContext.Default.BoldCreateShareRequest);
        using var message = new HttpRequestMessage(HttpMethod.Post, "v2/shares")
        {
            Content = new StringContent(requestJson, Encoding.UTF8, "application/json"),
        };
        message.Options.Set(RequestJson, requestJson);
        using var response = await SendAsync(message, cancellationToken);
        var refusal = await ReadRefusalAsync(response, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Conflict && CodeOf(refusal) == DuplicateExternalId) {
            // Expected after an answer that was lost: the share exists, and the caller takes it over.
            Log(LogLevel.Information, message, (int)response.StatusCode, refusal, "duplicate");
            return null;
        }

        EnsureSuccess(message, response, refusal);
        var created = await ReadAsync(message, response, BookingJsonContext.Default.BoldCreateShareResponse, cancellationToken);
        return created is { ShareId: > 0 } ? created : throw InvalidResponse(message, response);
    }

    /// <summary>Deletes the share. One that is already gone counts as deleted.</summary>
    internal async Task DeleteShareAsync(long shareId, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, $"v2/shares/{shareId}");
        using var response = await SendAsync(message, cancellationToken);
        var refusal = await ReadRefusalAsync(response, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) {
            Log(LogLevel.Information, message, (int)response.StatusCode, refusal, "already-gone");
            return;
        }

        EnsureSuccess(message, response, refusal);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        message.Headers.Authorization = settings.Credentials.Authorization();
        try {
            using var client = clients.CreateClient(BoldWebKeyEndpoints.Client);
            return await client.SendAsync(message, cancellationToken);
        } catch (HttpRequestException exception) {
            Log(LogLevel.Warning, message, null, null, "network");
            throw new BoldUnavailableException("network", exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            Log(LogLevel.Warning, message, null, null, "timeout");
            throw new BoldUnavailableException("timeout", exception);
        } catch (OperationCanceledException) {
            // The time that was given ran out: there is no answer to log.
            Log(LogLevel.Warning, message, null, null, "cancelled");
            throw;
        }
    }

    /// <summary>The text of an answer that is not a success, read once (empty when it cannot be read); null for a success.</summary>
    private static async Task<string?> ReadRefusalAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) {
            return null;
        }

        try {
            return await response.Content.ReadAsStringAsync(cancellationToken);
        } catch (Exception exception) when (exception is HttpRequestException or IOException) {
            return "";
        }
    }

    /// <summary>
    /// Throws for an answer that is not a success, after logging the request and what Bold said. The exception keeps only the
    /// status and, when its error body has one, the <c>code</c> (only when that is a plain identifier).
    /// </summary>
    private void EnsureSuccess(HttpRequestMessage message, HttpResponseMessage response, string? refusal)
    {
        if (response.IsSuccessStatusCode) {
            return;
        }

        var status = (int)response.StatusCode;
        var category = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? "unauthorized" : "provider-error";
        Log(LogLevel.Warning, message, status, refusal, category);
        throw new BoldUnavailableException(category, status, CodeOf(refusal));
    }

    /// <summary>The <c>code</c> (or <c>errorCode</c>) of an error answer. Null when there is none, the body is not JSON, or it is not a plain identifier.</summary>
    private static string? CodeOf(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) {
            return null;
        }

        try {
            var error = JsonSerializer.Deserialize(body, BookingJsonContext.Default.BoldError);
            return new[] { error?.Code, error?.ErrorCode }.FirstOrDefault(IsIdentifier);
        } catch (JsonException) {
            return null;
        }
    }

    /// <summary>A code is something like <c>DuplicateShareExternalId</c>; anything else could be free text.</summary>
    private static bool IsIdentifier(string? code) =>
        code is { Length: > 0 and <= 64 } && code.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.');

    private async Task<T?> ReadAsync<T>(HttpRequestMessage message, HttpResponseMessage response,
        JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        try {
            return await response.Content.ReadFromJsonAsync(typeInfo, cancellationToken);
        } catch (JsonException exception) {
            throw InvalidResponse(message, response, exception);
        } catch (HttpRequestException exception) {
            Log(LogLevel.Warning, message, (int)response.StatusCode, null, "network");
            throw new BoldUnavailableException("network", exception);
        }
    }

    /// <summary>A success status with an answer that cannot be used. Logged without the answer: see the remarks of this class.</summary>
    private BoldUnavailableException InvalidResponse(HttpRequestMessage message, HttpResponseMessage response, Exception? inner = null)
    {
        Log(LogLevel.Warning, message, (int)response.StatusCode, null, "invalid-response");
        return new BoldUnavailableException("invalid-response", inner);
    }

    /// <summary>One line per call that was not successful: the request, as sent, and Bold's answer. Named scalar properties only.</summary>
    private void Log(LogLevel level, HttpRequestMessage message, int? status, string? response, string category) =>
        logger.Log(level, "Bold call was not successful: {BoldMethod} {BoldUrl} ({FailureCategory}, status {BoldStatus}); request {BoldRequestJson}; response {BoldResponseJson}",
            message.Method.Method, message.RequestUri?.OriginalString, category, status,
            BoldLogText.Request(message.Options.TryGetValue(RequestJson, out var json) ? json : null), BoldLogText.Response(status, response));
}
