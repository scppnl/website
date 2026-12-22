using System.Net;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

[TestClass]
public sealed class AccessRequestAuthorizationTests
{
    public static IEnumerable<object[]> Routes => AccessRequestRoutes.Every;

    public static IEnumerable<object[]> Paths => AccessRequestRoutes.Paths;

    [TestMethod]
    [DynamicData(nameof(Paths))]
    public async Task EveryRouteRequiresASignedInUser(string method, string path)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendAsync(new HttpMethod(method), path, json: AccessTestHost.BodyFor(new HttpMethod(method), path));

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.AreEqual("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
        var envelope = await ApiBody.EnvelopeAsync(response);
        Assert.AreEqual("unauthorized", envelope.GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual(response.Headers.GetValues("X-Trace-Id").Single(), envelope.GetProperty("trace").GetProperty("traceId").GetString());
        Assert.AreEqual(0, host.Jwks.Requests);
    }

    [TestMethod]
    [DynamicData(nameof(Routes))]
    public async Task SignedInUserMaySubmitAndSeeBlockedPeriodsButNotManage(string method, string path, bool managersOnly)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(new HttpMethod(method), path, TestTokens.Valid());

        Assert.AreEqual(managersOnly ? HttpStatusCode.Forbidden : AccessRequestRoutes.Open(new HttpMethod(method)), response.StatusCode);
    }

    [TestMethod]
    [DynamicData(nameof(Paths))]
    public async Task ManagerMayUseEveryRoute(string method, string path)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(new HttpMethod(method), path, TestTokens.Manager());

        Assert.AreEqual(AccessRequestRoutes.Allowed(new HttpMethod(method), path), response.StatusCode);
    }

    [TestMethod]
    [DataRow("access-requests.manager")]
    [DataRow("access-requests")]
    [DataRow("manage")]
    [DataRow("ACCESS-REQUESTS.MANAGE")]
    [DataRow("bookings.manage")]
    public async Task OnlyTheExactPermissionManages(string permission)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests", TestTokens.WithPermissions(permission));

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.AreEqual("forbidden", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
    }

    [TestMethod]
    public async Task ManagerAmongOtherPermissionsMayManage()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests",
            TestTokens.WithPermissions("bookings.manage", AccessTestHost.ManagePermission, "contact.read"));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task ThePermissionThatManagesIsConfigurable()
    {
        await using var host = await AccessTestHost.StartAsync(builder => builder.Configuration["Access:ManagePermission"] = "toegang.beheer");

        using var oldPermission = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests", TestTokens.Manager());
        using var newPermission = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests", TestTokens.WithPermissions("toegang.beheer"));

        Assert.AreEqual(HttpStatusCode.Forbidden, oldPermission.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, newPermission.StatusCode);
    }

    [TestMethod]
    [DynamicData(nameof(Paths))]
    public async Task ATokenWithoutAnEmailAddressIsForbiddenEverywhere(string method, string path)
    {
        await using var host = await AccessTestHost.StartAsync();
        var token = TestTokens.Create(new TokenSpec { Email = null, Permissions = [AccessTestHost.ManagePermission] });

        using var response = await host.SendWithTokenAsync(new HttpMethod(method), path, token);

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.IsEmpty(host.Cloud.FirestoreCalls);
        Assert.IsEmpty(host.Cloud.Policies.Calls);
    }
}
