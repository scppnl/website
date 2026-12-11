using System.Net;
using Scpp.Shared.Api.Authentication.UnitTests.Testing;

namespace Scpp.Shared.Api.Authentication.UnitTests.Authentication;

/// <summary>What a valid token still has to be: a signed-in user with an e-mail address, and a holder of the permission for managing.</summary>
[TestClass]
public sealed class PolicyTests
{
    [TestMethod]
    public async Task OnlyRoutesThatOptOutAreOpenToAnonymousCallers()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var open = await host.SendAsync(HttpMethod.Get, AuthTestHost.PublicPath);
        using var signedIn = await host.SendAsync(HttpMethod.Get, AuthTestHost.MePath);
        using var managed = await host.SendAsync(HttpMethod.Get, AuthTestHost.ManagePath);

        Assert.AreEqual(HttpStatusCode.OK, open.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, signedIn.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, managed.StatusCode);
    }

    [TestMethod]
    public async Task SignedInUserWithoutThePermissionCanUseTheFallbackButNotTheManagePolicy()
    {
        await using var host = await AuthTestHost.StartAsync();
        var token = TestTokens.Create(new TokenSpec { Permissions = ["other.manage"] });

        using var me = await host.SendWithTokenAsync(HttpMethod.Get, AuthTestHost.MePath, token);
        using var managed = await host.SendWithTokenAsync(HttpMethod.Get, AuthTestHost.ManagePath, token);

        Assert.AreEqual(HttpStatusCode.OK, me.StatusCode);
        Assert.AreEqual(HttpStatusCode.Forbidden, managed.StatusCode);
    }

    [TestMethod]
    public async Task HolderOfThePermissionCanUseTheManagePolicy()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, AuthTestHost.ManagePath, TestTokens.Manager());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    [DataRow("things.manage.more")]
    [DataRow("things")]
    [DataRow("THINGS.MANAGE")]
    public async Task PermissionMustMatchExactly(string permission)
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(
            HttpMethod.Get, AuthTestHost.ManagePath, TestTokens.Create(new TokenSpec { Permissions = [permission] }));

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [TestMethod]
    public async Task TokenWithoutAnEmailIsForbiddenEvenWithThePermission()
    {
        await using var host = await AuthTestHost.StartAsync();
        var token = TestTokens.Create(new TokenSpec { Email = null, Permissions = [AuthTestHost.ManagePermission] });

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, AuthTestHost.ManagePath, token);

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [TestMethod]
    public async Task EmailAddressOfTheUserIsLowercaseAndComesFromTheToken()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(
            HttpMethod.Get, AuthTestHost.MePath, TestTokens.Create(new TokenSpec { Email = "Karin@SCPP.nl" }));

        Assert.AreEqual("karin@scpp.nl", await response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task RefusedTokensAreLoggedByReasonAndNeverByContent()
    {
        await using var host = await AuthTestHost.StartAsync();
        var token = TestTokens.Create(new TokenSpec { Subject = null, Email = "secret.person@scpp.nl" });

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, AuthTestHost.MePath, token);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        StringAssert.Contains(host.Logs.Text, "missing-subject");
        Assert.DoesNotContain("secret.person", host.Logs.Text);
        Assert.DoesNotContain(token, host.Logs.Text);
    }
}
