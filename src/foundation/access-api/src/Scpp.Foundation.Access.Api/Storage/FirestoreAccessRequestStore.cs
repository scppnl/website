using System.Net;
using System.Net.Http.Headers;
using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.Google;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>
/// Stores requests in the <c>access-requests</c> collection of the project's Firestore database, through its REST API with the
/// Cloud Run service account's token. Firestore deletes a document once its <c>expiresAt</c> has passed.
/// </summary>
internal sealed class FirestoreAccessRequestStore(
    IHttpClientFactory clients, MetadataTokenSource tokens, FirestoreSettings settings) : IAccessRequestStore
{
    internal const string Collection = "access-requests";

    /// <summary>An id is random, so a clash is not expected; a few fresh ids make it harmless anyway.</summary>
    private const int Attempts = 3;

    public async Task<AccessRequestRecord> CreateAsync(AccessRequestRecord request, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++) {
            if (await TryCreateAsync(request, cancellationToken)) {
                return request;
            }

            request = request with { Id = AccessRequestId.New() };
        }

        throw new GoogleUnavailableException("id-conflict");
    }

    /// <summary>Creates the document; false when the id is already taken.</summary>
    private async Task<bool> TryCreateAsync(AccessRequestRecord request, CancellationToken cancellationToken)
    {
        var path = $"v1/projects/{settings.ProjectId}/databases/(default)/documents/{Collection}?documentId={Uri.EscapeDataString(request.Id)}";
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUri, path))
        {
            Content = FirestoreAccessRequestDocument.ToContent(request),
        };
        // The emulator accepts the fixed token "owner" as an administrator; the real service gets the service account's token.
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
            settings.EmulatorHost is null ? await tokens.GetAsync(cancellationToken) : "owner");

        try {
            using var client = clients.CreateClient(GoogleEndpoints.CloudClient);
            using var response = await client.SendAsync(message, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Conflict) {
                return false;
            }

            return response.IsSuccessStatusCode ? true : throw new GoogleUnavailableException("provider-error");
        } catch (HttpRequestException exception) {
            throw new GoogleUnavailableException("network", exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            throw new GoogleUnavailableException("timeout", exception);
        }
    }
}
