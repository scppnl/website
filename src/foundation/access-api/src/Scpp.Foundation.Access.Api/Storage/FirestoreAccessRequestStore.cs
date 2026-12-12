using System.Buffers;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Google;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>
/// Stores requests in the <c>access-requests</c> collection of the project's Firestore database, through its REST API with the
/// Cloud Run service account's token. Firestore deletes a document once its <c>expiresAt</c> has passed, which can take a
/// while, so this store treats such a document as gone already.
/// </summary>
internal sealed class FirestoreAccessRequestStore(
    IHttpClientFactory clients, MetadataAccessTokenSource tokens, FirestoreSettings settings, TimeProvider clock) : IAccessRequestStore
{
    internal const string Collection = "access-requests";
    private const string BoardNotificationClaims = "access-request-board-notifications";

    /// <summary>An id is random, so a clash is not expected; a few fresh ids make it harmless anyway.</summary>
    private const int Attempts = 3;

    public async Task<StoredAccessRequest> CreateAsync(AccessRequestRecord request, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++) {
            if (await TryCreateAsync(Collection, request.Id, FirestoreAccessRequestDocument.ToContent(request), cancellationToken) is { } updateTime) {
                return new(request, updateTime);
            }

            request = request with { Id = AccessRequestId.New() };
        }

        throw new GoogleUnavailableException("id-conflict");
    }

    public async Task<bool> TryClaimBoardNotificationAsync(string memberId, DateTimeOffset submittedAt, CancellationToken cancellationToken)
    {
        const long secondsPerHour = 3600;
        var hour = submittedAt.ToUnixTimeSeconds() / secondsPerHour;
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds((hour + 1) * secondsPerHour);
        // Every API instance competes to create the same document without storing the member ID.
        var key = string.Create(CultureInfo.InvariantCulture, $"{hour}:{memberId}");
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return await TryCreateAsync(BoardNotificationClaims, id, FirestoreAccessRequestDocument.ToExpirationContent(expiresAt), cancellationToken) is not null;
    }

    public async Task<StoredAccessRequest?> GetAsync(string id, CancellationToken cancellationToken)
    {
        if (!AccessRequestId.IsValid(id)) {
            return null;
        }

        using var message = new HttpRequestMessage(HttpMethod.Get, DocumentUri(id));
        using var response = await SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) {
            return null;
        }

        using var document = await ReadJsonAsync(response, cancellationToken);
        var stored = FirestoreAccessRequestReader.Read(document.RootElement);
        return IsExpired(stored.Request) ? null : stored;
    }

    public async Task<IReadOnlyList<StoredAccessRequest>> ListAsync(AccessRequestStatus? status, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUri, $"{settings.DocumentsPath}:runQuery"))
        {
            Content = QueryContent(status),
        };
        using var response = await SendAsync(message, cancellationToken);
        using var results = await ReadJsonAsync(response, cancellationToken);
        if (results.RootElement.ValueKind != JsonValueKind.Array) {
            throw new GoogleUnavailableException("invalid-response");
        }

        // An empty result is one element without a document, which only carries the read time.
        return [.. results.RootElement.EnumerateArray()
            .Where(result => result.TryGetProperty("document", out _))
            .Select(result => FirestoreAccessRequestReader.Read(result.GetProperty("document")))
            .Where(stored => !IsExpired(stored.Request))];
    }

    public async Task<AccessRequestUpdate> UpdateAsync(AccessRequestRecord request, string updateTime, CancellationToken cancellationToken)
    {
        var mask = string.Join('&', FirestoreAccessRequestDocument.DecisionFields.Select(field => $"updateMask.fieldPaths={field}"));
        var uri = new Uri($"{DocumentUri(request.Id)}?{mask}&currentDocument.updateTime={Uri.EscapeDataString(updateTime)}");
        using var message = new HttpRequestMessage(HttpMethod.Patch, uri)
        {
            Content = FirestoreAccessRequestDocument.ToDecisionContent(request),
        };
        using var response = await SendAsync(message, cancellationToken);
        if (response.IsSuccessStatusCode) {
            return new(AccessRequestUpdateResult.Updated, await ReadUpdateTimeAsync(response, cancellationToken));
        }

        return response.StatusCode switch
        {
            HttpStatusCode.NotFound => new(AccessRequestUpdateResult.NotFound, null),
            HttpStatusCode.Conflict => new(AccessRequestUpdateResult.Conflict, null),
            HttpStatusCode.BadRequest when await IsFailedPreconditionAsync(response, cancellationToken) => new(AccessRequestUpdateResult.Conflict, null),
            _ => throw new GoogleUnavailableException("provider-error"),
        };
    }

    private Uri DocumentUri(string id) => new(settings.BaseUri, $"{settings.DocumentsPath}/{Collection}/{Uri.EscapeDataString(id)}");

    private bool IsExpired(AccessRequestRecord request) => request.ExpiresAt <= clock.GetUtcNow();

    /// <summary>Creates the document and returns its version; null when the id is already taken.</summary>
    private async Task<string?> TryCreateAsync(string collection, string id, HttpContent content, CancellationToken cancellationToken)
    {
        var uri = new Uri(settings.BaseUri, $"{settings.DocumentsPath}/{collection}?documentId={Uri.EscapeDataString(id)}");
        using var message = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = content,
        };
        using var response = await SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Conflict) {
            return null;
        }

        if (!response.IsSuccessStatusCode) {
            throw new GoogleUnavailableException("provider-error");
        }

        return await ReadUpdateTimeAsync(response, cancellationToken);
    }

    /// <summary>The <c>updateTime</c> of the document a successful write answers with: the version the next change has to name.</summary>
    private static async Task<string> ReadUpdateTimeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var document = await ReadJsonAsync(response, cancellationToken);
        if (document.RootElement.ValueKind == JsonValueKind.Object &&
            document.RootElement.TryGetProperty("updateTime", out var updateTime) &&
            updateTime.ValueKind == JsonValueKind.String && updateTime.GetString() is { Length: > 0 } value) {
            return value;
        }

        throw new GoogleUnavailableException("invalid-response");
    }

    /// <summary>
    /// Sends the request as the service account and returns every answer that is not a transport failure. Callers decide what a
    /// status means; only what went wrong on the way (never a payload) is reported.
    /// </summary>
    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        try {
            // The emulator accepts the fixed token "owner" as an administrator; the real service gets the service account's token.
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
                settings.EmulatorHost is null ? await tokens.GetAsync(cancellationToken) : "owner");
            using var client = clients.CreateClient(FirestoreClients.Rest);
            return await client.SendAsync(message, cancellationToken);
        } catch (MetadataTokenException exception) {
            throw new GoogleUnavailableException(exception.Category, exception);
        } catch (HttpRequestException exception) {
            throw new GoogleUnavailableException("network", exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            throw new GoogleUnavailableException("timeout", exception);
        }
    }

    /// <summary>The body of a successful answer as JSON; anything else (an error status, a body that is not JSON) is unusable.</summary>
    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode) {
            throw new GoogleUnavailableException("provider-error");
        }

        try {
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        } catch (JsonException exception) {
            throw new GoogleUnavailableException("invalid-response", exception);
        }
    }

    /// <summary>Firestore answers a failed precondition with <c>400</c> and the status <c>FAILED_PRECONDITION</c>.</summary>
    private static async Task<bool> IsFailedPreconditionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try {
            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return body.RootElement.TryGetProperty("error", out var error) &&
                error.TryGetProperty("status", out var status) && status.GetString() == "FAILED_PRECONDITION";
        } catch (JsonException) {
            return false;
        }
    }

    private static ByteArrayContent QueryContent(AccessRequestStatus? status)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteStartObject("structuredQuery");
            WriteFrom(writer);
            if (status is { } wanted) {
                WriteStatusFilter(writer, wanted);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        var content = new ByteArrayContent(buffer.WrittenSpan.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    private static void WriteFrom(Utf8JsonWriter writer)
    {
        writer.WriteStartArray("from");
        writer.WriteStartObject();
        writer.WriteString("collectionId", Collection);
        writer.WriteEndObject();
        writer.WriteEndArray();
    }

    /// <summary>One equality filter needs no composite index; the endpoint sorts the result.</summary>
    private static void WriteStatusFilter(Utf8JsonWriter writer, AccessRequestStatus status)
    {
        writer.WriteStartObject("where");
        writer.WriteStartObject("fieldFilter");
        writer.WriteStartObject("field");
        writer.WriteString("fieldPath", "status");
        writer.WriteEndObject();
        writer.WriteString("op", "EQUAL");
        writer.WriteStartObject("value");
        writer.WriteString("stringValue", EnumWireName.Of(status, AccessJsonContext.Default.AccessRequestStatus));
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }
}
