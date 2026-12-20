using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Scpp.Shared.Api.Hosting.Google;

namespace Scpp.Shared.Firestore;

/// <summary>Nothing from a request or an answer is put in an exception.</summary>
public sealed class FirestoreClient(IHttpClientFactory clients, MetadataAccessTokenSource tokens, FirestoreSettings settings)
{
    public const string DatastoreScope = "https://www.googleapis.com/auth/datastore";

    public async Task<FirestoreTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUri, $"{settings.DocumentsPath}:beginTransaction"))
        {
            Content = FirestoreTransactionBody.Empty(),
        };
        using var response = await SendAsync(message, cancellationToken);
        using var body = await ReadJsonAsync(response, cancellationToken);
        if (body.RootElement.ValueKind == JsonValueKind.Object && body.RootElement.TryGetProperty("transaction", out var id) &&
            id.ValueKind == JsonValueKind.String && id.GetString() is { Length: > 0 } value) {
            return new(value);
        }

        throw new FirestoreException("invalid-response");
    }

    /// <summary>Exists so that nothing the transaction read stays locked until it times out.</summary>
    public async Task RollbackAsync(FirestoreTransaction transaction, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUri, $"{settings.DocumentsPath}:rollback"))
        {
            Content = FirestoreTransactionBody.Of(transaction),
        };
        using var response = await SendAsync(message, cancellationToken);
        if (!response.IsSuccessStatusCode) {
            throw new FirestoreException("provider-error");
        }
    }

    public async Task<FirestoreDocument?> GetAsync(string collection, string id, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, DocumentUri(collection, id));
        using var response = await SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) {
            return null;
        }

        using var document = await ReadJsonAsync(response, cancellationToken);
        return FirestoreDocument.Parse(document.RootElement);
    }

    public Task<IReadOnlyList<FirestoreDocument>> QueryAsync(HttpContent query, CancellationToken cancellationToken) =>
        QueryAsync(query, null, cancellationToken);

    /// <summary>The commit that ends the transaction does not apply when a document the query would return has appeared or changed since.</summary>
    public async Task<IReadOnlyList<FirestoreDocument>> QueryAsync(HttpContent query, FirestoreTransaction? transaction, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUri, $"{settings.DocumentsPath}:runQuery"))
        {
            Content = transaction is null ? query : await FirestoreTransactionBody.InAsync(query, transaction, cancellationToken),
        };
        using var response = await SendAsync(message, cancellationToken);
        using var results = await ReadJsonAsync(response, cancellationToken);
        if (results.RootElement.ValueKind != JsonValueKind.Array) {
            throw new FirestoreException("invalid-response");
        }

        // Look at every element before anything is returned: an error after valid rows means the rows are not the whole answer.
        var documents = new List<FirestoreDocument>();
        foreach (var result in results.RootElement.EnumerateArray()) {
            if (result.ValueKind != JsonValueKind.Object) {
                throw new FirestoreException("invalid-response");
            }

            if (result.TryGetProperty("error", out _)) {
                throw new FirestoreException("provider-error");
            }

            // An empty result is one element without a document, which only carries the read time.
            if (result.TryGetProperty("document", out var document)) {
                documents.Add(FirestoreDocument.Parse(document));
            }
        }

        return documents;
    }

    public async Task<FirestoreWriteResult> CreateAsync(string collection, string id, HttpContent fields, CancellationToken cancellationToken)
    {
        var uri = new Uri($"{DocumentUri(collection, id)}?currentDocument.exists=false");
        using var message = new HttpRequestMessage(HttpMethod.Patch, uri) { Content = fields };
        using var response = await SendAsync(message, cancellationToken);
        if (response.IsSuccessStatusCode) {
            return new(FirestoreWriteOutcome.Written, await ReadUpdateTimeAsync(response, cancellationToken));
        }

        return response.StatusCode == HttpStatusCode.Conflict || await IsFailedPreconditionAsync(response, cancellationToken)
            ? new(FirestoreWriteOutcome.AlreadyExists, null)
            : throw new FirestoreException("provider-error");
    }

    public async Task<FirestoreWriteResult> UpdateAsync(string collection, string id, FirestoreUpdate update, CancellationToken cancellationToken)
    {
        var mask = string.Join('&', update.FieldPaths.Select(path => $"updateMask.fieldPaths={Uri.EscapeDataString(path)}"));
        var uri = new Uri($"{DocumentUri(collection, id)}?{mask}&currentDocument.updateTime={Uri.EscapeDataString(update.UpdateTime)}");
        using var message = new HttpRequestMessage(HttpMethod.Patch, uri) { Content = update.Fields };
        using var response = await SendAsync(message, cancellationToken);
        if (response.IsSuccessStatusCode) {
            return new(FirestoreWriteOutcome.Written, await ReadUpdateTimeAsync(response, cancellationToken));
        }

        return response.StatusCode switch
        {
            HttpStatusCode.NotFound => new(FirestoreWriteOutcome.NotFound, null),
            HttpStatusCode.Conflict => new(FirestoreWriteOutcome.Changed, null),
            HttpStatusCode.BadRequest when await IsFailedPreconditionAsync(response, cancellationToken) => new(FirestoreWriteOutcome.Changed, null),
            _ => throw new FirestoreException("provider-error"),
        };
    }

    public Task<FirestoreCommitResult> CommitAsync(IReadOnlyList<FirestoreWrite> writes, CancellationToken cancellationToken) =>
        CommitAsync(writes, null, cancellationToken);

    public async Task<FirestoreCommitResult> CommitAsync(IReadOnlyList<FirestoreWrite> writes, FirestoreTransaction? transaction, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUri, $"{settings.DocumentsPath}:commit"))
        {
            Content = await FirestoreCommitBody.BuildAsync(settings.DocumentsPath, writes, transaction, cancellationToken),
        };
        using var response = await SendAsync(message, cancellationToken);
        if (response.IsSuccessStatusCode) {
            return new(FirestoreCommitOutcome.Committed, await ReadWriteResultsAsync(response, writes, cancellationToken));
        }

        // A precondition that is not met is 400 FAILED_PRECONDITION, or 409 for a create over a document and for an aborted commit;
        // 404 is an update of a document that is gone.
        return response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict || await IsFailedPreconditionAsync(response, cancellationToken)
            ? new(FirestoreCommitOutcome.NotApplied, [])
            : throw new FirestoreException("provider-error");
    }

    private static async Task<IReadOnlyList<string?>> ReadWriteResultsAsync(HttpResponseMessage response, IReadOnlyList<FirestoreWrite> writes, CancellationToken cancellationToken)
    {
        using var body = await ReadJsonAsync(response, cancellationToken);
        if (body.RootElement.ValueKind != JsonValueKind.Object || !body.RootElement.TryGetProperty("writeResults", out var results) ||
            results.ValueKind != JsonValueKind.Array || results.GetArrayLength() != writes.Count) {
            throw new FirestoreException("invalid-response");
        }

        var times = new List<string?>(writes.Count);
        foreach (var (result, write) in results.EnumerateArray().Zip(writes)) {
            var time = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("updateTime", out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
            // A delete has no update time. A create or an update without one leaves the caller without the version its next change names.
            if (write.Fields is not null && string.IsNullOrEmpty(time)) {
                throw new FirestoreException("invalid-response");
            }

            times.Add(string.IsNullOrEmpty(time) ? null : time);
        }

        return times;
    }

    private Uri DocumentUri(string collection, string id) =>
        new(settings.BaseUri, $"{settings.DocumentsPath}/{Uri.EscapeDataString(collection)}/{Uri.EscapeDataString(id)}");

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        try {
            // The emulator accepts the fixed token "owner" as an administrator; the real service gets the service account's token.
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
                settings.EmulatorHost is null ? await tokens.GetAsync(cancellationToken) : "owner");
            using var client = clients.CreateClient(FirestoreClients.Rest);
            return await client.SendAsync(message, cancellationToken);
        } catch (MetadataTokenException exception) {
            throw new FirestoreException(exception.Category, exception);
        } catch (HttpRequestException exception) {
            throw new FirestoreException("network", exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            throw new FirestoreException("timeout", exception);
        }
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode) {
            throw new FirestoreException("provider-error");
        }

        try {
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        } catch (JsonException exception) {
            throw new FirestoreException("invalid-response", exception);
        }
    }

    private static async Task<string> ReadUpdateTimeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var document = await ReadJsonAsync(response, cancellationToken);
        if (document.RootElement.ValueKind == JsonValueKind.Object &&
            document.RootElement.TryGetProperty("updateTime", out var updateTime) &&
            updateTime.ValueKind == JsonValueKind.String && updateTime.GetString() is { Length: > 0 } value) {
            return value;
        }

        throw new FirestoreException("invalid-response");
    }

    /// <summary>Firestore answers a failed precondition with <c>400</c> and the status <c>FAILED_PRECONDITION</c>.</summary>
    private static async Task<bool> IsFailedPreconditionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode != HttpStatusCode.BadRequest) {
            return false;
        }

        try {
            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return body.RootElement.TryGetProperty("error", out var error) &&
                error.TryGetProperty("status", out var status) && status.GetString() == "FAILED_PRECONDITION";
        } catch (JsonException) {
            return false;
        }
    }
}
