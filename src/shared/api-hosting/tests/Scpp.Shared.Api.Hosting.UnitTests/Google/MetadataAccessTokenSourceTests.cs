using System.Net;
using System.Net.Http.Json;
using Scpp.Shared.Api.Hosting.Google;

namespace Scpp.Shared.Api.Hosting.UnitTests.Google;

[TestClass]
public sealed class MetadataAccessTokenSourceTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private static HttpResponseMessage Token(string token, int expiresIn = 3600) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = token, expires_in = expiresIn }) };

    [TestMethod]
    public async Task AskForTheScopeWithTheMetadataFlavorHeader()
    {
        var handler = new StubHandler(_ => Token("t1"));
        var source = new MetadataAccessTokenSource(new HttpClient(handler), "https://www.googleapis.com/auth/cloud-platform", new FakeClock(Start));

        Assert.AreEqual("t1", await source.GetAsync(CancellationToken.None));

        var request = handler.Requests.Single();
        StringAssert.Contains(request.RequestUri!.AbsoluteUri, "scopes=https%3A%2F%2Fwww.googleapis.com%2Fauth%2Fcloud-platform");
        Assert.AreEqual("Google", request.Headers.GetValues("Metadata-Flavor").Single());
    }

    [TestMethod]
    public async Task ATokenIsReusedUntilShortlyBeforeItExpires()
    {
        var clock = new FakeClock(Start);
        var count = 0;
        var handler = new StubHandler(_ => Token($"t{++count}", 3600));
        var source = new MetadataAccessTokenSource(new HttpClient(handler), "scope", clock);

        Assert.AreEqual("t1", await source.GetAsync(CancellationToken.None));
        clock.Advance(TimeSpan.FromMinutes(58));
        Assert.AreEqual("t1", await source.GetAsync(CancellationToken.None));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.AreEqual("t2", await source.GetAsync(CancellationToken.None));
        Assert.AreEqual(2, handler.Calls);
    }

    [TestMethod]
    public async Task ConcurrentCallsShareOneFetch()
    {
        var handler = new StubHandler(_ => Token("t1"));
        var source = new MetadataAccessTokenSource(new HttpClient(handler), "scope", new FakeClock(Start));

        var tokens = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => source.GetAsync(CancellationToken.None)));

        Assert.IsTrue(tokens.All(token => token == "t1"));
        Assert.AreEqual(1, handler.Calls);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.InternalServerError, "provider-error")]
    [DataRow(HttpStatusCode.NotFound, "provider-error")]
    public async Task AFailureStatusIsAProviderError(HttpStatusCode status, string category)
    {
        var source = new MetadataAccessTokenSource(new HttpClient(new StubHandler(_ => new HttpResponseMessage(status))), "scope", new FakeClock(Start));

        var exception = await Assert.ThrowsAsync<MetadataTokenException>(() => source.GetAsync(CancellationToken.None));

        Assert.AreEqual(category, exception.Category);
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("{\"access_token\":\"x\",\"expires_in\":0}")]
    [DataRow("not json")]
    public async Task AnUnusableAnswerIsInvalid(string body)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        var source = new MetadataAccessTokenSource(new HttpClient(handler), "scope", new FakeClock(Start));

        var exception = await Assert.ThrowsAsync<MetadataTokenException>(() => source.GetAsync(CancellationToken.None));

        Assert.AreEqual("invalid-response", exception.Category);
    }

    [TestMethod]
    public async Task ANetworkFailureIsReportedAsSuchWithoutDetails()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("connection refused: 169.254.169.254"));
        var source = new MetadataAccessTokenSource(new HttpClient(handler), "scope", new FakeClock(Start));

        var exception = await Assert.ThrowsAsync<MetadataTokenException>(() => source.GetAsync(CancellationToken.None));

        Assert.AreEqual("network", exception.Category);
        Assert.DoesNotContain("169.254", exception.Message);
    }
}
