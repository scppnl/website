using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Scpp.Foundation.Access.Api.Serialization;

namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>
/// The only part of the Bold API this service uses. It can look up existing users, and list, make and delete shares. It
/// has no way to create a user or an invitation, and must never get one.
/// </summary>
internal sealed class BoldClient(IHttpClientFactory clients, BoldSettings settings, BoldBudgets budgets)
{
    private const int PageSize = 100;
    private const int MaxPages = 20;
    private const string DuplicateExternalId = "DuplicateShareExternalId";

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
        using var message = new HttpRequestMessage(HttpMethod.Post, "v2/shares")
        {
            Content = JsonContent.Create(share, AccessJsonContext.Default.BoldCreateShareRequest),
        };
        using var response = await SendAsync(message, cancellationToken);
        string? refusal = null;
        if (response.StatusCode == HttpStatusCode.Conflict) {
            // The body of an answer can be read once, so a conflict that is not a duplicate hands what it read on.
            refusal = await ReadErrorCodeAsync(response, cancellationToken);
            if (refusal == DuplicateExternalId) {
                return null;
            }
        }

        await EnsureSuccessAsync(response, refusal, cancellationToken);
        var created = await ReadAsync(response, AccessJsonContext.Default.BoldCreateShareResponse, cancellationToken);
        return created is { ShareId: > 0 } ? created.ShareId : throw new BoldUnavailableException("invalid-response");
    }

    /// <summary>Deletes the share. One that is already gone counts as deleted.</summary>
    internal async Task DeleteShareAsync(long shareId, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, $"v2/shares/{shareId}");
        using var response = await SendAsync(message, cancellationToken);
        if (response.StatusCode != HttpStatusCode.NotFound) {
            await EnsureSuccessAsync(response, null, cancellationToken);
        }
    }

    /// <summary>All pages of a list, 100 at a time; Bold documents no total, so a page that is not full is the last.</summary>
    private async Task<IReadOnlyList<T>> ListAsync<T>(string path, JsonTypeInfo<T[]> typeInfo, CancellationToken cancellationToken)
    {
        var all = new List<T>();
        for (var page = 0; page < MaxPages; page++) {
            using var message = new HttpRequestMessage(HttpMethod.Get, $"{path}&size={PageSize}&offset={page * PageSize}");
            using var response = await SendAsync(message, cancellationToken);
            await EnsureSuccessAsync(response, null, cancellationToken);
            var items = await ReadAsync(response, typeInfo, cancellationToken);
            // JSON can say `null` for the list or for an entry of it: neither is something to guess a user or a share from.
            if (items is null || items.Any(item => item is null)) {
                throw new BoldUnavailableException("invalid-response");
            }

            all.AddRange(items);
            if (items.Length < PageSize) {
                return all;
            }
        }

        // More than 2000 matches is not something this organization has; do not guess from a partial list.
        throw new BoldUnavailableException("invalid-response");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        message.Headers.Authorization = settings.Credentials.Authorization();
        try {
            using var client = clients.CreateClient(BoldEndpoints.Client);
            return await client.SendAsync(message, cancellationToken);
        } catch (HttpRequestException exception) {
            throw new BoldUnavailableException("network", exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            throw new BoldUnavailableException("timeout", exception);
        }
    }

    /// <summary>
    /// Throws for an answer that is not a success. What Bold said about it is kept for the log: the status and, when its error body has
    /// one, the <c>code</c> (only when that is a plain identifier). Its message is never kept: it can name people.
    /// </summary>
    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string? codeRead, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) {
            return;
        }

        var status = (int)response.StatusCode;
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) {
            throw new BoldUnavailableException("unauthorized", status, null);
        }

        throw new BoldUnavailableException("provider-error", status, codeRead ?? await ReadErrorCodeAsync(response, cancellationToken));
    }

    /// <summary>The <c>code</c> of an error answer. Null when there is none, the body is not JSON, or the code is not a plain identifier.</summary>
    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try {
            var error = await response.Content.ReadFromJsonAsync(AccessJsonContext.Default.BoldError, cancellationToken);
            return IsIdentifier(error?.Code) ? error!.Code : null;
        } catch (Exception exception) when (exception is JsonException or NotSupportedException or HttpRequestException or IOException) {
            return null;
        }
    }

    /// <summary>A code is something like <c>DuplicateShareExternalId</c>; anything else could be free text with a name in it.</summary>
    private static bool IsIdentifier(string? code) =>
        code is { Length: > 0 and <= 64 } && code.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.');

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        try {
            return await response.Content.ReadFromJsonAsync(typeInfo, cancellationToken);
        } catch (JsonException exception) {
            throw new BoldUnavailableException("invalid-response", exception);
        } catch (HttpRequestException exception) {
            throw new BoldUnavailableException("network", exception);
        }
    }
}
