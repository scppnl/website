using Microsoft.Extensions.Configuration;
using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Configuration;

[TestClass]
public sealed class AccessEmailSettingsTests
{
    private static IConfiguration Configure(params (string Key, string? Value)[] changes)
    {
        var values = new Dictionary<string, string?>
        {
            ["AccessEmail:From"] = AccessTestHost.From,
            ["AccessEmail:ReplyTo"] = AccessTestHost.ReplyTo,
            ["AccessEmail:BoardTo"] = AccessTestHost.BoardTo,
            ["AccessEmail:ManageUrl"] = AccessTestHost.ManageUrl,
            ["ACCESS_GMAIL_OAUTH_JSON"] = AccessTestHost.GmailCredentials,
        };
        foreach (var (key, value) in changes) {
            values[key] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [TestMethod]
    public void ValidConfigurationIsLoaded()
    {
        var settings = AccessEmailSettings.Load(Configure(), new TestHostEnvironment("Production"));

        Assert.AreEqual(AccessTestHost.From, settings.From);
        Assert.AreEqual(AccessTestHost.ReplyTo, settings.ReplyTo);
        Assert.AreEqual(AccessTestHost.BoardTo, settings.BoardTo);
        Assert.AreEqual(AccessTestHost.ManageUrl, settings.ManageUrl.AbsoluteUri);
        Assert.AreEqual("test-client", settings.Credentials.ClientId);
    }

    [TestMethod]
    [DataRow("AccessEmail:From", null)]
    [DataRow("AccessEmail:From", "")]
    [DataRow("AccessEmail:From", "Name <noreply@blokhutdewildert.nl>")]
    [DataRow("AccessEmail:From", "a@example.org,b@example.org")]
    [DataRow("AccessEmail:ReplyTo", null)]
    [DataRow("AccessEmail:ReplyTo", "not an address")]
    [DataRow("AccessEmail:BoardTo", null)]
    [DataRow("AccessEmail:BoardTo", "a@example.org\r\nBcc: victim@example.org")]
    [DataRow("AccessEmail:ManageUrl", null)]
    [DataRow("AccessEmail:ManageUrl", "not a url")]
    [DataRow("AccessEmail:ManageUrl", "/beheer/toegangsaanvragen")]
    [DataRow("AccessEmail:ManageUrl", "http://blokhutdewildert.nl/beheer")]
    [DataRow("AccessEmail:ManageUrl", "https://user:pass@blokhutdewildert.nl/beheer")]
    [DataRow("AccessEmail:ManageUrl", "https://blokhutdewildert.nl/beheer#fragment")]
    [DataRow("AccessEmail:ManageUrl", "https://blokhutdewildert.nl/be heer")]
    [DataRow("AccessEmail:ManageUrl", "https://localhost/beheer")]
    [DataRow("ACCESS_GMAIL_OAUTH_JSON", null)]
    [DataRow("ACCESS_GMAIL_OAUTH_JSON", "{secret-data")]
    [DataRow("ACCESS_GMAIL_OAUTH_JSON", """{"client_id":"secret-data"}""")]
    public void InvalidConfigurationStopsTheHostWithoutLeakingSecrets(string key, string? value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            AccessEmailSettings.Load(Configure((key, value)), new TestHostEnvironment("Production")));

        Assert.IsFalse(exception.ToString().Contains("secret-data", StringComparison.Ordinal));
        StringAssert.Contains(exception.Message, "ACCESS_GMAIL_OAUTH_JSON");
    }

    [TestMethod]
    [DataRow("http://localhost:4200/beheer/toegangsaanvragen")]
    [DataRow("https://localhost:4200/beheer/toegangsaanvragen")]
    [DataRow("http://127.0.0.1:4200/beheer/toegangsaanvragen")]
    public void ALoopbackUrlIsAllowedInDevelopmentOnly(string url)
    {
        var settings = AccessEmailSettings.Load(Configure(("AccessEmail:ManageUrl", url)), new TestHostEnvironment("Development"));

        Assert.AreEqual(url, settings.ManageUrl.AbsoluteUri);
        Assert.Throws<InvalidOperationException>(() =>
            AccessEmailSettings.Load(Configure(("AccessEmail:ManageUrl", url)), new TestHostEnvironment("Production")));
    }

    [TestMethod]
    public void TheCredentialsCannotBePrintedByAccident()
    {
        var settings = AccessEmailSettings.Load(Configure(), new TestHostEnvironment("Production"));

        var printed = settings.ToString() + settings.Credentials;

        Assert.IsFalse(printed.Contains("test-secret", StringComparison.Ordinal));
        Assert.IsFalse(printed.Contains("test-refresh", StringComparison.Ordinal));
    }
}
