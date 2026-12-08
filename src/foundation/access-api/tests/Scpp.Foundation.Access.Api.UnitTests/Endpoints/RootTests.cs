using System.Net;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

[TestClass]
public sealed class RootTests
{
    [TestMethod]
    public async Task RootAnswersTheSmokeCheckWithoutAToken()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Get, "/");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("Access API", await response.Content.ReadAsStringAsync());
        Assert.HasCount(1, response.Headers.GetValues("X-Trace-Id"));
        Assert.AreEqual(0, host.Jwks.Requests);
    }

    [TestMethod]
    public async Task UnknownPathsAreUnauthorizedForAnonymousCallersSoRoutesStayHidden()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Get, "/missing");

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task UnknownPathsAreNotFound()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/missing", TestTokens.Manager());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual("not-found", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
    }

    [TestMethod]
    [DataRow("/api/access/requests")]
    [DataRow("/API/access/requests")]
    [DataRow("/access/requests/abc123/decisions")]
    [DataRow("/access-requests")]
    [DataRow("/access-requests/abc123")]
    [DataRow("/access")]
    [DataRow("/access/requests-x")]
    public async Task PathsWithAnApiSegmentAVerbOrTheOldNameAreNotRoutes(string path)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, path, TestTokens.Manager());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    [TestMethod]
    [DataRow("PATCH", "/access/requests/abc123")]
    [DataRow("PUT", "/access/requests/abc123")]
    [DataRow("DELETE", "/access/requests")]
    [DataRow("POST", "/access/requests/abc123/decision")]
    [DataRow("GET", "/access/requests/abc123/decision")]
    public async Task MethodsThatAResourceDoesNotOfferAreNotAllowed(string method, string path)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(new HttpMethod(method), path, TestTokens.Manager(), json: "{}");

        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }
}
