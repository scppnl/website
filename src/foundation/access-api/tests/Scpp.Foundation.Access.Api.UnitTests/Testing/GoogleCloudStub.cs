using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>Stands in for the metadata server and Firestore's REST API. Nothing leaves the process.</summary>
internal sealed class GoogleCloudStub : HttpMessageHandler
{
    private readonly ConcurrentQueue<HttpStatusCode> firestoreStatuses = new();
    private int metadataRequests;

    internal ConcurrentQueue<FirestoreCall> FirestoreCalls { get; } = new();

    internal int MetadataRequests => Volatile.Read(ref metadataRequests);

    /// <summary>The scopes the metadata server was asked for.</summary>
    internal ConcurrentQueue<string?> MetadataScopes { get; } = new();

    internal HttpStatusCode MetadataStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>When set, Firestore cannot be reached at all.</summary>
    internal Exception? FirestoreFailure { get; set; }

    /// <summary>The statuses of the next Firestore answers, in order; after that it answers 200.</summary>
    internal void FirestoreAnswers(params HttpStatusCode[] statuses)
    {
        foreach (var status in statuses) {
            firestoreStatuses.Enqueue(status);
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        if (uri is { Host: "metadata.google.internal", AbsolutePath: "/computeMetadata/v1/instance/service-accounts/default/token" }) {
            Interlocked.Increment(ref metadataRequests);
            var query = QueryHelpers.ParseQuery(uri.Query);
            MetadataScopes.Enqueue(query.TryGetValue("scopes", out var scopes) ? scopes.ToString() : null);
            return request.Headers.Contains("Metadata-Flavor") && MetadataStatus == HttpStatusCode.OK
                ? Json(HttpStatusCode.OK, """{"access_token":"service-account-token","expires_in":3600,"token_type":"Bearer"}""")
                : new HttpResponseMessage(MetadataStatus == HttpStatusCode.OK ? HttpStatusCode.Forbidden : MetadataStatus);
        }

        if (uri is { Host: "firestore.googleapis.com" } && uri.AbsolutePath.EndsWith("/documents/access-requests", StringComparison.Ordinal)) {
            var query = QueryHelpers.ParseQuery(uri.Query);
            FirestoreCalls.Enqueue(new(
                query.TryGetValue("documentId", out var id) ? id.ToString() : null,
                uri.AbsolutePath,
                request.Headers.Authorization?.ToString(),
                await request.Content!.ReadAsStringAsync(cancellationToken)));
            if (FirestoreFailure is not null) {
                throw FirestoreFailure;
            }

            return Json(firestoreStatuses.TryDequeue(out var status) ? status : HttpStatusCode.OK, "{}");
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
