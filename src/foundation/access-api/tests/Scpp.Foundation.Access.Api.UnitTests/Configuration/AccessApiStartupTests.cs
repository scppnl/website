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
