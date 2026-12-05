using System.Net;
using System.Text.Json;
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
        Assert.AreEqual(0, host.Jwks.Requests);
    }

    [TestMethod]
    [DynamicData(nameof(Routes))]
    public async Task SignedInUserMaySubmitButNotManage(string method, string path, bool managersOnly)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(new HttpMethod(method), path, TestTokens.Valid());

        Assert.AreEqual(managersOnly ? HttpStatusCode.Forbidden : HttpStatusCode.Created, response.StatusCode);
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

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", TestTokens.WithPermissions(permission));

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [TestMethod]
    public async Task ManagerAmongOtherPermissionsMayManage()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests",
            TestTokens.WithPermissions("bookings.manage", AccessTestHost.ManagePermission, "contact.read"));

        Assert.AreEqual(HttpStatusCode.NotImplemented, response.StatusCode);
    }

    [TestMethod]
    public async Task ThePermissionThatManagesIsConfigurable()
    {
        await using var host = await AccessTestHost.StartAsync(builder => builder.Configuration["Access:ManagePermission"] = "toegang.beheer");

        using var oldPermission = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", TestTokens.Manager());
        using var newPermission = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", TestTokens.WithPermissions("toegang.beheer"));

        Assert.AreEqual(HttpStatusCode.Forbidden, oldPermission.StatusCode);
        Assert.AreEqual(HttpStatusCode.NotImplemented, newPermission.StatusCode);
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
    }

    [TestMethod]
    public async Task UnfinishedRoutesAnswerWithAProblemDocument()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", TestTokens.Manager());

        Assert.AreEqual(HttpStatusCode.NotImplemented, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual(501, body.RootElement.GetProperty("status").GetInt32());
        Assert.AreEqual("Not implemented", body.RootElement.GetProperty("title").GetString());
    }
}
