using System.Net.Http.Headers;
using Scpp.Shared.Api.Hosting.Google;

namespace Scpp.Shared.Api.Hosting.Telemetry;

/// <summary>
/// Signs the exporter's requests with the service account's access token. The OTLP/HTTP exporter sends with the synchronous
/// <see cref="HttpClient.Send(HttpRequestMessage)"/>, which skips <see cref="SendAsync"/>, so both paths are signed.
/// </summary>
internal sealed class GoogleBearerTokenHandler(MetadataAccessTokenSource tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Sign(request, await tokens.GetAsync(cancellationToken));
        return await base.SendAsync(request, cancellationToken);
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // The exporter calls this on its own background thread, never on a request thread, so waiting for the (cached) token is safe.
        Sign(request, tokens.GetAsync(cancellationToken).GetAwaiter().GetResult());
        return base.Send(request, cancellationToken);
    }

    private static void Sign(HttpRequestMessage request, string token) =>
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
}
