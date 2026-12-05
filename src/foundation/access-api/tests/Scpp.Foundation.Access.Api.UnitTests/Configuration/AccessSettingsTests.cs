using Microsoft.Extensions.Configuration;
using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Configuration;

[TestClass]
public sealed class AccessSettingsTests
{
    [TestMethod]
    public void ValidConfigurationIsLoadedWithTheDefaultPermission()
    {
        var settings = AccessSettings.Load(Configure(), new TestHostEnvironment("Production"));

        Assert.AreEqual("https://auth.example.org", settings.IssuerValue);
        Assert.AreEqual("https://api.example.org", settings.AudienceValue);
        Assert.AreEqual("https://auth.example.org/auth/jwks", settings.JwksUri.AbsoluteUri);
        Assert.AreEqual("access-requests.manage", settings.ManagePermission);
    }

    [TestMethod]
    public void ThePermissionCanBeConfigured()
    {
        var settings = AccessSettings.Load(Configure(("Access:ManagePermission", "toegang.beheer")), new TestHostEnvironment("Production"));

        Assert.AreEqual("toegang.beheer", settings.ManagePermission);
    }

    [TestMethod]
    [DataRow("Access:Auth:Issuer", null)]
    [DataRow("Access:Auth:Issuer", " ")]
    [DataRow("Access:Auth:Issuer", "http://auth.example.org")]
    [DataRow("Access:Auth:Issuer", "https://auth.example.org/")]
    [DataRow("Access:Auth:Issuer", "https://auth.example.org/path")]
    [DataRow("Access:Auth:Issuer", "https://user:pass@auth.example.org")]
    [DataRow("Access:Auth:Issuer", "https://localhost")]
    [DataRow("Access:Auth:Issuer", "not a url")]
    [DataRow("Access:Auth:Audience", null)]
    [DataRow("Access:Auth:Audience", "http://api.example.org")]
    [DataRow("Access:Auth:Audience", "https://api.example.org/path")]
    [DataRow("Access:ManagePermission", "")]
    [DataRow("Access:ManagePermission", "Access.Manage")]
    [DataRow("Access:ManagePermission", "access..manage")]
    [DataRow("Access:ManagePermission", "access manage")]
    public void InvalidConfigurationIsRejectedAtStartup(string key, string? value)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            AccessSettings.Load(Configure((key, value)), new TestHostEnvironment("Production")));
    }

    [TestMethod]
    public void DevelopmentMayUseLocalhostOverHttpButProductionMayNot()
    {
        var local = Configure(("Access:Auth:Issuer", "http://localhost:5082"), ("Access:Auth:Audience", "http://localhost:5083"));

        var settings = AccessSettings.Load(local, new TestHostEnvironment("Development"));

        Assert.AreEqual("http://localhost:5082/auth/jwks", settings.JwksUri.AbsoluteUri);
        Assert.ThrowsExactly<InvalidOperationException>(() => AccessSettings.Load(local, new TestHostEnvironment("Production")));
    }

    private static IConfiguration Configure(params (string Key, string? Value)[] overrides)
    {
        var values = new Dictionary<string, string?>
        {
            ["Access:Auth:Issuer"] = "https://auth.example.org",
            ["Access:Auth:Audience"] = "https://api.example.org",
        };
        foreach (var (key, value) in overrides) {
            values[key] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
