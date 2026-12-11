using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Scpp.Shared.Api.Authentication.UnitTests.Testing;

namespace Scpp.Shared.Api.Authentication.UnitTests.Authentication;

/// <summary>The settings that decide which tokens are accepted must be exact; anything else stops the host from starting.</summary>
[TestClass]
public sealed class SettingsTests
{
    [TestMethod]
    public void IssuerAndAudienceAreReadFromTheSectionTheHostNames()
    {
        var settings = BearerAuthenticationSettings.Load(Configuration(("Things:Auth:Issuer", AuthTestHost.Issuer), ("Things:Auth:Audience", AuthTestHost.Audience)),
            Environment(Environments.Production), "Things:Auth");

        Assert.AreEqual(AuthTestHost.Issuer, settings.IssuerValue);
        Assert.AreEqual(AuthTestHost.Audience, settings.AudienceValue);
        Assert.AreEqual("https://auth.example.org/auth/jwks", settings.JwksUri.AbsoluteUri);
    }

    [TestMethod]
    [DataRow(null, "https://api.example.org")]
    [DataRow("https://auth.example.org", null)]
    [DataRow("", "https://api.example.org")]
    [DataRow("https://auth.example.org/", "https://api.example.org")]
    [DataRow("https://auth.example.org/path", "https://api.example.org")]
    [DataRow("https://user@auth.example.org", "https://api.example.org")]
    [DataRow("http://auth.example.org", "https://api.example.org")]
    [DataRow("https://auth.example.org", "http://api.example.org")]
    [DataRow("not an origin", "https://api.example.org")]
    [DataRow("https://localhost:5001", "https://api.example.org")]
    public void MissingOrUnsafeOriginsAreRefused(string? issuer, string? audience)
    {
        var configuration = Configuration(("Things:Auth:Issuer", issuer), ("Things:Auth:Audience", audience));

        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            BearerAuthenticationSettings.Load(configuration, Environment(Environments.Production), "Things:Auth"));

        StringAssert.Contains(error.Message, "Things:Auth:Issuer");
    }

    [TestMethod]
    [DataRow("http://localhost:5001")]
    [DataRow("https://127.0.0.1:5001")]
    public void LoopbackIsAllowedInDevelopmentOnly(string origin)
    {
        var configuration = Configuration(("Things:Auth:Issuer", origin), ("Things:Auth:Audience", AuthTestHost.Audience));

        var settings = BearerAuthenticationSettings.Load(configuration, Environment(Environments.Development), "Things:Auth");

        Assert.AreEqual(origin, settings.IssuerValue);
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            BearerAuthenticationSettings.Load(configuration, Environment(Environments.Production), "Things:Auth"));
    }

    [TestMethod]
    public void PermissionIsReadFromTheSettingOrTheDefault()
    {
        Assert.AreEqual("a.b", ApiPermission.OrDefault(Configuration(("Things:Permission", "a.b")), "Things:Permission", "other.name"));
        Assert.AreEqual("other.name", ApiPermission.OrDefault(Configuration(), "Things:Permission", "other.name"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Things.Manage")]
    [DataRow("things..manage")]
    [DataRow("things manage")]
    [DataRow("things.")]
    public void PermissionThatIsNotANameIsRefused(string value) =>
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            ApiPermission.Required(Configuration(("Things:Permission", value)), "Things:Permission"));

    [TestMethod]
    public void PermissionWithoutASettingOrADefaultIsRefused() =>
        Assert.ThrowsExactly<InvalidOperationException>(() => ApiPermission.Required(Configuration(), "Things:Permission"));

    private static IConfiguration Configuration(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value))).Build();

    private static IHostEnvironment Environment(string name) => new TestHostEnvironment(name);
}
