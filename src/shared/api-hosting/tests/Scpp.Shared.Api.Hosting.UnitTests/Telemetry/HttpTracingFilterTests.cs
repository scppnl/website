using Scpp.Shared.Api.Hosting.Telemetry;

namespace Scpp.Shared.Api.Hosting.UnitTests.Telemetry;

[TestClass]
public sealed class HttpTracingFilterTests
{
    private static readonly TelemetrySettings Settings = new("websites-514515", new Uri(TelemetrySettings.DefaultEndpoint), 1);

    [TestMethod]
    [DataRow("https://telemetry.googleapis.com/v1/traces", false)]
    [DataRow("http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/token?scopes=x", false)]
    [DataRow("https://firestore.googleapis.com/v1/projects/p/databases/(default)/documents", true)]
    [DataRow("https://gmail.googleapis.com/gmail/v1/users/me/messages/send", true)]
    public void OnlyTheTraceExportAndItsTokenAreLeftOutOfTheTraces(string url, bool traced)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        Assert.AreEqual(traced, TelemetrySetup.ShouldTrace(request, Settings));
    }
}
