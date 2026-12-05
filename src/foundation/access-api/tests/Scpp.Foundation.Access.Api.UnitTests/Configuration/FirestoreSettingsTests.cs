using Microsoft.Extensions.Configuration;
using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Configuration;

[TestClass]
public sealed class FirestoreSettingsTests
{
    [TestMethod]
    public void TheRealServiceIsUsedByDefault()
    {
        var settings = FirestoreSettings.Load(Configure(("Access:Firestore:ProjectId", "scpp-prod-123")), new TestHostEnvironment("Production"));

        Assert.AreEqual("scpp-prod-123", settings.ProjectId);
        Assert.IsNull(settings.EmulatorHost);
        Assert.AreEqual("https://firestore.googleapis.com/", settings.BaseUri.AbsoluteUri);
    }

    [TestMethod]
    public void AnEmulatorIsAllowedInDevelopment()
    {
        var settings = FirestoreSettings.Load(
            Configure(("Access:Firestore:ProjectId", "demo-scpp"), ("Access:Firestore:EmulatorHost", "localhost:8085")), new TestHostEnvironment("Development"));

        Assert.AreEqual("http://localhost:8085/", settings.BaseUri.AbsoluteUri);
    }

    [TestMethod]
    [DataRow("Production")]
    [DataRow("Testing")]
    public void AnEmulatorIsRefusedOutsideDevelopment(string environment)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => FirestoreSettings.Load(
            Configure(("Access:Firestore:ProjectId", "demo-scpp"), ("Access:Firestore:EmulatorHost", "localhost:8085")), new TestHostEnvironment(environment)));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("Upper-Case")]
    [DataRow("short")]
    [DataRow("1-starts-with-digit")]
    [DataRow("ends-with-dash-")]
    [DataRow("has/slash-in-it")]
    [DataRow("has space in it")]
    public void AnInvalidProjectIdStopsTheHost(string? projectId)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            FirestoreSettings.Load(Configure(("Access:Firestore:ProjectId", projectId)), new TestHostEnvironment("Production")));
    }

    [TestMethod]
    [DataRow("localhost")]
    [DataRow("http://localhost:8085")]
    [DataRow("localhost:8085/path")]
    [DataRow("user@localhost:8085")]
    public void AnInvalidEmulatorHostStopsTheHost(string host)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => FirestoreSettings.Load(
            Configure(("Access:Firestore:ProjectId", "demo-scpp"), ("Access:Firestore:EmulatorHost", host)), new TestHostEnvironment("Development")));
    }

    private static IConfiguration Configure(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value))).Build();
}
