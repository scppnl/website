using Microsoft.Extensions.Configuration;
using Scpp.Foundation.Auth.Api.Configuration;
using Scpp.Foundation.Auth.Api.UnitTests.Testing;

namespace Scpp.Foundation.Auth.Api.UnitTests.Configuration;

[TestClass]
public sealed class TokenSettingsTests
{
    [TestMethod]
    public void ValidAudienceIsLoadedWithoutATrailingSlash()
    {
        var settings = TokenSettings.Load(Configure("https://api.example.org"), new TestHostEnvironment("Production"));

        Assert.AreEqual("https://api.example.org", settings.AudienceValue);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(" ")]
    [DataRow("http://api.example.org")]
    [DataRow("https://api.example.org/")]
    [DataRow("https://api.example.org/path")]
    [DataRow("https://user:pass@api.example.org")]
    [DataRow("https://localhost")]
    [DataRow("not a url")]
    public void InvalidAudienceIsRejectedAtStartup(string? audience)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            TokenSettings.Load(Configure(audience), new TestHostEnvironment("Production")));
    }

    [TestMethod]
    public void DevelopmentMayUseLocalhostOverHttpButProductionMayNot()
    {
        var local = Configure("http://localhost:5083");

        Assert.AreEqual("http://localhost:5083", TokenSettings.Load(local, new TestHostEnvironment("Development")).AudienceValue);
        Assert.ThrowsExactly<InvalidOperationException>(() => TokenSettings.Load(local, new TestHostEnvironment("Production")));
    }

    private static IConfiguration Configure(string? audience) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:Tokens:Audience"] = audience }).Build();
}
