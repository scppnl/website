using System.Net.Http.Headers;
using Scpp.Shared.Api.Hosting.Google;

namespace Scpp.Shared.Api.Hosting.Telemetry;

/// <summary>Signs the exporter's requests with the service account's access token.</summary>
internal sealed class GoogleBearerTokenHandler(MetadataAccessTokenSource tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetAsync(cancellationToken));
        return await base.SendAsync(request, cancellationToken);
    }
}
