using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Configuration;

[TestClass]
public sealed class AccessApiStartupTests
{
    [TestMethod]
    public async Task MissingIssuerStopsTheHost()
    {
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            AccessTestHost.StartAsync(builder => builder.Configuration["Access:Auth:Issuer"] = null));
    }

    [TestMethod]
    public async Task MissingAudienceStopsTheHost()
    {
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            AccessTestHost.StartAsync(builder => builder.Configuration["Access:Auth:Audience"] = null));
    }

    [TestMethod]
    [DataRow("Access:Auth:Issuer", "http://auth.example.org")]
    [DataRow("Access:Auth:Issuer", "https://auth.example.org/")]
    [DataRow("Access:Auth:Issuer", "https://localhost")]
    [DataRow("Access:Auth:Audience", "http://api.example.org")]
    [DataRow("Access:Auth:Audience", "https://api.example.org/path")]
    [DataRow("Access:ManagePermission", "")]
    [DataRow("Access:ManagePermission", "Access.Manage")]
    [DataRow("Access:ManagePermission", "access..manage")]
    [DataRow("Access:ManagePermission", "access manage")]
    public async Task InvalidAuthenticationSettingsStopTheHost(string key, string value)
    {
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            AccessTestHost.StartAsync(builder => builder.Configuration[key] = value));
    }

    [TestMethod]
    public async Task ConfiguredManagePermissionLetsAManagerIn()
    {
        await using var host = await AccessTestHost.StartAsync(builder => builder.Configuration["Access:ManagePermission"] = "toegang.beheer");

        using var manager = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests", TestTokens.Create(new TokenSpec { Permissions = ["toegang.beheer"] }));
        using var defaultPermission = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests", TestTokens.Create(new TokenSpec { Permissions = [AccessTestHost.ManagePermission] }));

        Assert.AreEqual(System.Net.HttpStatusCode.OK, manager.StatusCode);
        Assert.AreEqual(System.Net.HttpStatusCode.Forbidden, defaultPermission.StatusCode);
    }

    [TestMethod]
    public async Task MissingFirestoreProjectStopsTheHost()
    {
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            AccessTestHost.StartAsync(builder => builder.Configuration["Access:Firestore:ProjectId"] = null));
    }

    [TestMethod]
    public async Task WildcardCorsOriginIsRejected()
    {
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            AccessTestHost.StartAsync(builder => builder.Configuration["Cors:AllowedOrigins:1"] = "*"));

        Assert.Contains("explicit origins", exception.Message);
    }

    [TestMethod]
    public async Task NoCorsOriginsIsRejected()
    {
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            AccessTestHost.StartAsync(builder => builder.Configuration["Cors:AllowedOrigins:0"] = null));
    }

    [TestMethod]
    [DataRow("AccessEmail:From")]
    [DataRow("AccessEmail:ReplyTo")]
    [DataRow("AccessEmail:BoardTo")]
    [DataRow("AccessEmail:ManageUrl")]
    [DataRow("ACCESS_GMAIL_OAUTH_JSON")]
    public async Task MissingEmailSettingsStopTheHost(string key)
    {
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            AccessTestHost.StartAsync(builder => builder.Configuration[key] = null));

        StringAssert.Contains(exception.Message, "ACCESS_GMAIL_OAUTH_JSON");
    }

    [TestMethod]
    public async Task BrokenCredentialsStopTheHostWithoutLeakingThem()
    {
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            AccessTestHost.StartAsync(builder => builder.Configuration["ACCESS_GMAIL_OAUTH_JSON"] = "{secret-data"));

        Assert.IsFalse(exception.ToString().Contains("secret-data", StringComparison.Ordinal));
    }
}
