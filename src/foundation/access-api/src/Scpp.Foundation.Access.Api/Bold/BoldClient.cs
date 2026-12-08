using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Scpp.Foundation.Access.Api.Serialization;

namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>
/// The only part of the Bold API this service uses. It can look up existing users, and list, make and delete shares. It
/// has no way to create a user or an invitation, and must never get one.
/// </summary>
/// <remarks>
/// A call that is not successful is logged once, where it is found: its method, URL (with the query), its request JSON and Bold's answer,
/// never a header (so never the key). The body of a successful answer is never logged: a list of users holds names and phone
/// numbers, and a made share can carry a web key that opens a door.
/// </remarks>
internal sealed class BoldClient(IHttpClientFactory clients, BoldSettings settings, BoldBudgets budgets, ILogger<BoldClient> logger)
{
    private const int PageSize = 100;
    private const int MaxPages = 20;
    private const string DuplicateExternalId = "DuplicateShareExternalId";

    /// <summary>The JSON a request was sent with, kept on the message so a failure can log it.</summary>
    private static readonly HttpRequestOptionsKey<string> RequestJson = new("Scpp.Bold.RequestJson");

    /// <summary>
    /// The ids of the users of the organization whose e-mail address is exactly <paramref name="email"/> (case aside). Bold's
    /// search is a wildcard over names, phone numbers and e-mail addresses, so its answer is filtered here.
    /// </summary>
    internal async Task<IReadOnlyList<long>> FindUserIdsByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var path = $"v2/users?organizationId={settings.OrganizationId}&search={Uri.EscapeDataString(email)}";
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(budgets.Lookup);
        IReadOnlyList<BoldUser> users;
        try {
            users = await ListAsync(path, AccessJsonContext.Default.BoldUserArray, budget.Token);
        } catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) {
            throw new BoldUnavailableException("timeout");
        }

        return [.. users.Where(user => string.Equals(user.EmailAddress, email, StringComparison.OrdinalIgnoreCase)).Select(user => user.Id).Distinct()];
    }

    /// <summary>The shares of one user on one device (of any origin; the caller recognizes its own by external id).</summary>
    internal Task<IReadOnlyList<BoldShare>> ListSharesAsync(long userId, long deviceId, CancellationToken cancellationToken) =>
        ListAsync($"v2/shares?organizationId={settings.OrganizationId}&userIds={userId}&deviceIds={deviceId}",
            AccessJsonContext.Default.BoldShareArray, cancellationToken);

    /// <summary>Makes the share and returns its id, or null when a share with this external id already exists.</summary>
    internal async Task<long?> CreateShareAsync(BoldCreateShareRequest share, CancellationToken cancellationToken)
    {
        var requestJson = JsonSerializer.Serialize(share, AccessJsonContext.Default.BoldCreateShareRequest);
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
        var created = await ReadAsync(message, response, AccessJsonContext.Default.BoldCreateShareResponse, cancellationToken);
        return created is { ShareId: > 0 } ? created.ShareId : throw InvalidResponse(message, response);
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

    /// <summary>All pages of a list, 100 at a time; Bold documents no total, so a page that is not full is the last.</summary>
    private async Task<IReadOnlyList<T>> ListAsync<T>(string path, JsonTypeInfo<T[]> typeInfo, CancellationToken cancellationToken)
    {
        var all = new List<T>();
        for (var page = 0; page < MaxPages; page++) {
            using var message = new HttpRequestMessage(HttpMethod.Get, $"{path}&size={PageSize}&offset={page * PageSize}");
            using var response = await SendAsync(message, cancellationToken);
            EnsureSuccess(message, response, await ReadRefusalAsync(response, cancellationToken));
            var items = await ReadAsync(message, response, typeInfo, cancellationToken);
            // JSON can say `null` for the list or for an entry of it: neither is something to guess a user or a share from.
            if (items is null || items.Any(item => item is null)) {
                throw InvalidResponse(message, response);
            }

            all.AddRange(items);
            if (items.Length < PageSize) {
                return all;
            }

            // More than 2000 matches is not something this organization has; do not guess from a partial list.
            if (page == MaxPages - 1) {
                throw InvalidResponse(message, response);
            }
        }

        throw new BoldUnavailableException("invalid-response");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        message.Headers.Authorization = settings.Credentials.Authorization();
        try {
            using var client = clients.CreateClient(BoldEndpoints.Client);
            return await client.SendAsync(message, cancellationToken);
        } catch (HttpRequestException exception) {
            Log(LogLevel.Warning, message, null, null, "network");
            throw new BoldUnavailableException("network", exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            Log(LogLevel.Warning, message, null, null, "timeout");
            throw new BoldUnavailableException("timeout", exception);
        } catch (OperationCanceledException) {
            // The time that was given ran out, or the caller gave up: there is no answer to log either way.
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
            var error = JsonSerializer.Deserialize(body, AccessJsonContext.Default.BoldError);
            return new[] { error?.Code, error?.ErrorCode }.FirstOrDefault(IsIdentifier);
        } catch (JsonException) {
            return null;
        }
    }

    /// <summary>A code is something like <c>DuplicateShareExternalId</c>; anything else could be free text.</summary>
    private static bool IsIdentifier(string? code) =>
        code is { Length: > 0 and <= 64 } && code.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.');

    private async Task<T?> ReadAsync<T>(HttpRequestMessage message, HttpResponseMessage response, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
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
