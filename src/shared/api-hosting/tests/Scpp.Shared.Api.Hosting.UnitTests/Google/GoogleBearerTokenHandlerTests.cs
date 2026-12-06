using System.Net;
using System.Net.Http.Json;
using Scpp.Shared.Api.Hosting.Google;
using Scpp.Shared.Api.Hosting.Telemetry;

namespace Scpp.Shared.Api.Hosting.UnitTests.Google;

[TestClass]
public sealed class GoogleBearerTokenHandlerTests
{
    [TestMethod]
    public async Task RequestsGoWithTheServiceAccountsToken()
    {
        var metadata = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = "abc", expires_in = 3600 }) });
        var upstream = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var tokens = new MetadataAccessTokenSource(new HttpClient(metadata), "scope", TimeProvider.System);
        using var client = new HttpClient(new GoogleBearerTokenHandler(tokens) { InnerHandler = upstream });

        using var response = await client.PostAsync("https://telemetry.googleapis.com/v1/traces", new ByteArrayContent([]));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("Bearer abc", upstream.Requests.Single().Headers.Authorization!.ToString());
    }

    [TestMethod]
    public void RequestsSentSynchronouslyGoWithTheTokenToo()
    {
        // The OTLP/HTTP exporter calls HttpClient.Send, which does not pass through SendAsync.
        var metadata = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = "abc", expires_in = 3600 }) });
        var upstream = new SyncStubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var tokens = new MetadataAccessTokenSource(new HttpClient(metadata), "scope", TimeProvider.System);
        using var client = new HttpClient(new GoogleBearerTokenHandler(tokens) { InnerHandler = upstream });
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://telemetry.googleapis.com/v1/traces") { Content = new ByteArrayContent([]) };

        using var response = client.Send(request);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("Bearer abc", upstream.Requests.Single().Headers.Authorization!.ToString());
    }
}
