using System.Net;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>Stands in for <c>GET /auth/jwks</c> of the auth API, and counts how often it is asked.</summary>
internal sealed class JwksStub : HttpMessageHandler
{
    private int requests;

    internal int Requests => Volatile.Read(ref requests);

    /// <summary>When set, the key set cannot be fetched.</summary>
    internal HttpStatusCode? Failure { get; set; }

    internal string? LastRequestUri { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref requests);
        LastRequestUri = request.RequestUri?.AbsoluteUri;
        return Task.FromResult(Failure is { } status
            ? new HttpResponseMessage(status)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(KeySet(), Encoding.UTF8, "application/json") });
    }

    private static string KeySet()
    {
        var point = TestKeys.Published.ExportParameters(false).Q;
        return $$"""
            {"keys":[{"kty":"EC","crv":"P-256","use":"sig","alg":"ES256","kid":"{{TestKeys.PublishedKeyId}}","x":"{{Base64UrlEncoder.Encode(point.X!)}}","y":"{{Base64UrlEncoder.Encode(point.Y!)}}"}]}
            """;
    }
}
