using System.Net;
using System.Text.Json;
using Scpp.Foundation.Auth.Api.UnitTests.Testing;

namespace Scpp.Foundation.Auth.Api.UnitTests.Endpoints;

[TestClass]
public sealed class JwksTests
{
    [TestMethod]
    public async Task EveryKeyOfTheRingIsPublishedAsAPublicKeyOnly()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.GetAsync("/auth/jwks");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType!.MediaType);
        Assert.HasCount(1, response.Headers.GetValues("X-Trace-Id"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var keys = body.RootElement.GetProperty("keys").EnumerateArray().ToArray();
        CollectionAssert.AreEqual(new[] { "t1", "t2" }, keys.Select(key => key.GetProperty("kid").GetString()).ToArray());
        foreach (var key in keys) {
            Assert.AreEqual("EC", key.GetProperty("kty").GetString());
            Assert.AreEqual("P-256", key.GetProperty("crv").GetString());
            Assert.AreEqual("sig", key.GetProperty("use").GetString());
            Assert.AreEqual("ES256", key.GetProperty("alg").GetString());
            Assert.IsFalse(key.TryGetProperty("d", out _));
        }
    }

    [TestMethod]
    public async Task NoSessionIsNeeded()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.GetAsync("/auth/jwks");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }
}
