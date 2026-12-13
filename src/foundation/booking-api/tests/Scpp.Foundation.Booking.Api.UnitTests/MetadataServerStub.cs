using System.Net;
using System.Text;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>The Cloud Run metadata server, which hands out the token Firestore is called with.</summary>
internal sealed class MetadataServerStub : HttpMessageHandler
{
    internal int Calls { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"access_token":"firestore-token","expires_in":3600}""", Encoding.UTF8, "application/json"),
        });
    }
}
