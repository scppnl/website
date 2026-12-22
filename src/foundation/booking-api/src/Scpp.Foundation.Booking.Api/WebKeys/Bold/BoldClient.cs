using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Scpp.Foundation.Booking.Api.Serialization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>The one user it makes is the temporary user of a reservation: a name, and nothing to invite or notify.</summary>
/// <remarks>
/// A call that is not successful is logged once, where it is found: its method, URL (with the query), its request JSON and Bold's answer,
/// never a header (so never the key). The body of a successful answer is never logged: a made share carries a WebKey that opens a door.
/// </remarks>
internal sealed class BoldClient(IHttpClientFactory clients, BoldWebKeySettings settings, ILogger<BoldClient> logger)
{
    private const int PageSize = 100;
    private const int MaxPages = 20;
    private const string DuplicateExternalId = "DuplicateShareExternalId";

    private static readonly HttpRequestOptionsKey<string> RequestJson = new("Scpp.Bold.RequestJson");

    /// <summary>For a call whose error answer can echo what was sent, which is the renter's name.</summary>
    private static readonly HttpRequestOptionsKey<bool> ResponseMayHoldName = new("Scpp.Bold.ResponseMayHoldName");

    /// <summary>
    /// Through the user id when it is known, otherwise through the user's external id. Bold's filters are not documented beyond their
    /// names, so the answer is checked here, as for users: a share without an external id could be anybody's (the access API's shares
    /// are to real people) and makes the answer something to guess from, so it is refused. A share with another external id is not
    /// ours and is left out, so it can never be deleted.
    /// </summary>
    internal async Task<IReadOnlyList<BoldShare>> ListSharesAsync(string reference, long? userId, CancellationToken cancellationToken)
    {
        var filter = userId is { } id ? $"userIds={id}" : $"userExternalId={Uri.EscapeDataString(reference)}";
        var shares = await ListAsync($"v2/shares?organizationId={settings.OrganizationId}&{filter}",
            BookingJsonContext.Default.BoldShareArray, cancellationToken);
        if (shares.Any(share => share.ExternalId is null)) {
            logger.LogWarning("Bold listed a share without an external id ({FailureCategory})", "invalid-response");
            throw new BoldUnavailableException("invalid-response");
        }

        return [.. shares.Where(share => share.ExternalId == reference)];
    }

    /// <summary>
    /// Bold's filter is Bold's: a user without an external id makes the answer something to guess from, so it is refused. A user
    /// with another external id is not ours and is left out.
    /// </summary>
    internal async Task<IReadOnlyList<BoldUser>> FindUsersAsync(string externalId, CancellationToken cancellationToken)
    {
        var users = await ListAsync($"v2/users?organizationId={settings.OrganizationId}&externalId={Uri.EscapeDataString(externalId)}",
            BookingJsonContext.Default.BoldUserArray, cancellationToken);
        if (users.Any(user => user.ExternalId is null)) {
            logger.LogWarning("Bold listed a user without an external id ({FailureCategory})", "invalid-response");
            throw new BoldUnavailableException("invalid-response");
        }

        return [.. users.Where(user => user.ExternalId == externalId)];
    }

    /// <summary>The name is the one thing about a renter that goes to Bold, so the request is not logged with it.</summary>
    internal async Task<long> CreateUserAsync(BoldCreateUserRequest user, CancellationToken cancellationToken)
    {
        var requestJson = JsonSerializer.Serialize(user, BookingJsonContext.Default.BoldCreateUserRequest);
        var loggedJson = JsonSerializer.Serialize(new BoldCreateUserRequest
        {
            OrganizationId = user.OrganizationId, FirstName = "(not logged)", ExternalId = user.ExternalId, Remarks = user.Remarks, AutoRemoveAfter = user.AutoRemoveAfter,
        }, BookingJsonContext.Default.BoldCreateUserRequest);
        using var message = new HttpRequestMessage(HttpMethod.Post, "v2/users")
        {
            Content = new StringContent(requestJson, Encoding.UTF8, "application/json"),
        };
        message.Options.Set(RequestJson, loggedJson);
        message.Options.Set(ResponseMayHoldName, true);
        using var response = await SendAsync(message, cancellationToken);
        EnsureSuccess(message, response, await ReadRefusalAsync(response, cancellationToken));
        var created = await ReadAsync(message, response, BookingJsonContext.Default.BoldCreateUserResponse, cancellationToken);
        return created is { UserId: > 0 } ? created.UserId : throw InvalidResponse(message, response);
    }

    /// <summary>Null when the user is gone.</summary>
    internal async Task<BoldUser?> GetUserAsync(long userId, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, $"v2/users/{userId}");
        using var response = await SendAsync(message, cancellationToken);
        var refusal = await ReadRefusalAsync(response, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) {
            Log(LogLevel.Information, message, (int)response.StatusCode, refusal, "already-gone");
            return null;
        }

        EnsureSuccess(message, response, refusal);
        return await ReadAsync(message, response, BookingJsonContext.Default.BoldUser, cancellationToken) ?? throw InvalidResponse(message, response);
    }

    /// <summary>One that is already gone counts as deleted. True when Bold accepted the deletion, false when it did not know the user.</summary>
    internal Task<bool> DeleteUserAsync(long userId, CancellationToken cancellationToken) => DeleteAsync($"v2/users/{userId}", cancellationToken);

    /// <summary>All pages of a list, 100 at a time.</summary>
    private async Task<IReadOnlyList<T>> ListAsync<T>(string path, JsonTypeInfo<T[]> typeInfo, CancellationToken cancellationToken)
    {
        var all = new List<T>();
        for (var page = 0; page < MaxPages; page++) {
            using var message = new HttpRequestMessage(HttpMethod.Get, $"{path}&size={PageSize}&offset={page * PageSize}");
            using var response = await SendAsync(message, cancellationToken);
            EnsureSuccess(message, response, await ReadRefusalAsync(response, cancellationToken));
            var items = await ReadAsync(message, response, typeInfo, cancellationToken);
            // JSON can say `null` for the list or for an entry of it: neither is something to guess from.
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
            // The caller looked first, so this is another request making the same share.
            Log(LogLevel.Information, message, (int)response.StatusCode, refusal, "duplicate");
            return null;
        }

        EnsureSuccess(message, response, refusal);
        var created = await ReadAsync(message, response, BookingJsonContext.Default.BoldCreateShareResponse, cancellationToken);
        return created is { ShareId: > 0 } ? created : throw InvalidResponse(message, response);
    }

    internal Task<bool> DeleteShareAsync(long shareId, CancellationToken cancellationToken) => DeleteAsync($"v2/shares/{shareId}", cancellationToken);

    /// <summary>True for an accepted deletion, false for a 404: what is already gone counts as deleted, but the difference is told.</summary>
    private async Task<bool> DeleteAsync(string path, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, path);
        using var response = await SendAsync(message, cancellationToken);
        var refusal = await ReadRefusalAsync(response, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) {
            Log(LogLevel.Information, message, (int)response.StatusCode, refusal, "already-gone");
            return false;
        }

        EnsureSuccess(message, response, refusal);
        return true;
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

    /// <summary>The exception keeps only the status and, when its error body has one, the <c>code</c> (only when that is a plain identifier).</summary>
    private void EnsureSuccess(HttpRequestMessage message, HttpResponseMessage response, string? refusal)
    {
        if (response.IsSuccessStatusCode) {
            return;
        }

        var status = (int)response.StatusCode;
        var category = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? "unauthorized" : "provider-error";
        var code = CodeOf(refusal);
        Log(LogLevel.Warning, message, status, message.Options.TryGetValue(ResponseMayHoldName, out var hidden) && hidden ? HiddenAnswer(code) : refusal, category);
        throw new BoldUnavailableException(category, status, code);
    }

    /// <summary>Only the status and the error code (an allowlisted identifier) of such an answer are logged, never its text.</summary>
    private static string HiddenAnswer(string? code) =>
        code is null ? "(not logged: may contain the renter's name)" : $"(not logged: may contain the renter's name; code {code})";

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

    /// <summary>Logged without the answer: see the remarks of this class.</summary>
    private BoldUnavailableException InvalidResponse(HttpRequestMessage message, HttpResponseMessage response, Exception? inner = null)
    {
        Log(LogLevel.Warning, message, (int)response.StatusCode, null, "invalid-response");
        return new BoldUnavailableException("invalid-response", inner);
    }

    private void Log(LogLevel level, HttpRequestMessage message, int? status, string? response, string category) =>
        logger.Log(level, "Bold call was not successful: {BoldMethod} {BoldUrl} ({FailureCategory}, status {BoldStatus}); request {BoldRequestJson}; response {BoldResponseJson}",
            message.Method.Method, message.RequestUri?.OriginalString, category, status,
            BoldLogText.Request(message.Options.TryGetValue(RequestJson, out var json) ? json : null), BoldLogText.Response(status, response));
}
