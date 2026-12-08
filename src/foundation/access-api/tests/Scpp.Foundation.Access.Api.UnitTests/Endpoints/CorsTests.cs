using System.Net;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

[TestClass]
public sealed class CorsTests
{
    public static IEnumerable<object[]> Paths => AccessRequestRoutes.Paths;

    [TestMethod]
    [DynamicData(nameof(Paths))]
    public async Task FrontendOriginMayPreflightEveryRouteWithAnAuthorizationHeader(string method, string path)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.PreflightAsync(path, AccessTestHost.FrontendOrigin, method);

        Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode);
        Assert.AreEqual(AccessTestHost.FrontendOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains(method, string.Join(',', response.Headers.GetValues("Access-Control-Allow-Methods")));
        var headers = string.Join(',', response.Headers.GetValues("Access-Control-Allow-Headers"));
        Assert.Contains("Authorization", headers, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("If-Match", headers, StringComparison.OrdinalIgnoreCase);
        Assert.IsFalse(response.Headers.Contains("Access-Control-Allow-Credentials"));
        Assert.AreEqual(0, host.Jwks.Requests);
    }

    [TestMethod]
    public async Task OtherOriginsGetNoPreflightApproval()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.PreflightAsync("/access/requests", "https://evil.example", "POST");

        Assert.IsFalse(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [TestMethod]
    public async Task AnswersToTheFrontendCarryItsOriginEvenWhenTheRequestIsRefused()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var refused = await host.SendAsync(HttpMethod.Get, "/access/requests", origin: AccessTestHost.FrontendOrigin);
        using var allowed = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests", TestTokens.Manager(), origin: AccessTestHost.FrontendOrigin);

        Assert.AreEqual(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.AreEqual(AccessTestHost.FrontendOrigin, refused.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.AreEqual(AccessTestHost.FrontendOrigin, allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("X-Trace-Id", refused.Headers.GetValues("Access-Control-Expose-Headers").Single());
        Assert.Contains("X-Trace-Id", allowed.Headers.GetValues("Access-Control-Expose-Headers").Single());
    }
}
