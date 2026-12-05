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
}
