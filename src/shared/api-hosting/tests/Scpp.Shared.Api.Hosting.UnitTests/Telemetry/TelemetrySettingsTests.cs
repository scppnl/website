using Microsoft.Extensions.Configuration;
using Scpp.Shared.Api.Hosting.Telemetry;

namespace Scpp.Shared.Api.Hosting.UnitTests.Telemetry;

[TestClass]
public sealed class TelemetrySettingsTests
{
    private static TelemetrySettings Load(params (string Key, string Value)[] values) =>
        TelemetrySettings.Load(new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(pair => pair.Key, pair => (string?)pair.Value)).Build());

    [TestMethod]
    public void NothingConfiguredMeansNoExport()
    {
        var settings = Load();

        Assert.IsFalse(settings.ExportEnabled);
        Assert.IsNull(settings.ProjectId);
        Assert.AreEqual(TelemetrySettings.DefaultEndpoint, settings.Endpoint.ToString());
        Assert.AreEqual(1d, settings.SamplingRatio);
    }

    [TestMethod]
    public void EnabledNeedsAProjectAndExportsToCloudTraceWithTheServiceAccount()
    {
        var settings = Load(("Telemetry:Enabled", "true"), ("Telemetry:ProjectId", "websites-514515"));

        Assert.IsTrue(settings.ExportEnabled);
        Assert.AreEqual("websites-514515", settings.ProjectId);
        Assert.IsTrue(settings.AuthenticateWithGoogle);
    }

    [TestMethod]
    public void AProjectWithoutEnabledStillMeansNoExport()
    {
        Assert.IsFalse(Load(("Telemetry:ProjectId", "websites-514515")).ExportEnabled);
    }

    [TestMethod]
    public void ALocalCollectorOverPlainHttpIsAllowedAndGetsNoGoogleToken()
    {
        var settings = Load(("Telemetry:Enabled", "true"), ("Telemetry:ProjectId", "demo-scpp"), ("Telemetry:Endpoint", "http://localhost:4318/v1/traces"));

        Assert.IsFalse(settings.AuthenticateWithGoogle);
    }

    [TestMethod]
    public void AnotherHttpsCollectorGetsNoGoogleToken()
    {
        var settings = Load(("Telemetry:Enabled", "true"), ("Telemetry:ProjectId", "demo-scpp"), ("Telemetry:Endpoint", "https://collector.example.org/v1/traces"));

        Assert.IsTrue(settings.ExportEnabled);
        Assert.IsFalse(settings.AuthenticateWithGoogle);
    }

    [TestMethod]
    [DataRow("https://telemetry.googleapis.com.evil.example/v1/traces")]
    [DataRow("https://evil.example/telemetry.googleapis.com/v1/traces")]
    [DataRow("https://telemetry.googleapis.com/v1/metrics")]
    [DataRow("https://telemetry.googleapis.com:8443/v1/traces")]
    public void OnlyGooglesOwnEndpointGetsTheToken(string endpoint)
    {
        Assert.IsFalse(Load(("Telemetry:Enabled", "true"), ("Telemetry:ProjectId", "demo-scpp"), ("Telemetry:Endpoint", endpoint)).AuthenticateWithGoogle);
    }

    [TestMethod]
    public void SamplingRatioIsRead()
    {
        Assert.AreEqual(0.25d, Load(("Telemetry:SamplingRatio", "0.25")).SamplingRatio);
    }

    [TestMethod]
    [DataRow("Telemetry:Enabled", "maybe")]
    [DataRow("Telemetry:Endpoint", "http://telemetry.example.org/v1/traces")]
    [DataRow("Telemetry:Endpoint", "not a uri")]
    [DataRow("Telemetry:SamplingRatio", "1.5")]
    [DataRow("Telemetry:SamplingRatio", "-0.1")]
    [DataRow("Telemetry:SamplingRatio", "half")]
    public void InvalidValuesAreRefusedAtStartup(string key, string value)
    {
        Assert.Throws<InvalidOperationException>(() => Load((key, value)));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("Not A Project")]
    [DataRow("x")]
    public void EnabledWithoutAValidProjectIsRefusedAtStartup(string? projectId)
    {
        var values = projectId is null
            ? new[] { ("Telemetry:Enabled", "true") }
            : [("Telemetry:Enabled", "true"), ("Telemetry:ProjectId", projectId)];

        Assert.Throws<InvalidOperationException>(() => Load(values));
    }
}
