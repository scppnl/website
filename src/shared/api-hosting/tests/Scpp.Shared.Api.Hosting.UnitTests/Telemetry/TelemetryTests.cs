using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Scpp.Shared.Api.Hosting.UnitTests.Google;
using Scpp.Shared.Api.Hosting.UnitTests.Testing;

namespace Scpp.Shared.Api.Hosting.UnitTests.Telemetry;

[TestClass]
public sealed class TelemetryTests
{
    private const string TraceId = "0af7651916cd43dd8448eb211c80319c";

    private static Action<Microsoft.AspNetCore.Builder.WebApplicationBuilder> Export(OtlpReceiver receiver) =>
        builder => builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Telemetry:Enabled"] = "true",
            ["Telemetry:ProjectId"] = "demo-scpp",
            ["Telemetry:Endpoint"] = receiver.Endpoint,
        });

    private static IReadOnlyList<Activity> Snapshot(List<Activity> spans)
    {
        lock (spans) {
            return [.. spans];
        }
    }

    [TestMethod]
    public async Task EveryRequestIsAServerSpanOfTheTraceTheResponseReports()
    {
        var spans = new List<Activity>();
        await using var host = await TestHost.StartAsync(spans: spans);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/widget");
        request.Headers.Add("traceparent", $"00-{TraceId}-b7ad6b7169203331-01");

        using var response = await host.Client.SendAsync(request);

        Assert.AreEqual(TraceId, response.Headers.GetValues("X-Trace-Id").Single());
        Assert.IsTrue(await Eventually.TrueAsync(() => Snapshot(spans).Any(span => span.Kind == ActivityKind.Server && span.TraceId.ToHexString() == TraceId)));
        var server = Snapshot(spans).Single(span => span.Kind == ActivityKind.Server && span.TraceId.ToHexString() == TraceId);
        Assert.AreEqual("b7ad6b7169203331", server.ParentSpanId.ToHexString());
        Assert.AreEqual("/widget", server.GetTagItem("url.path"));
    }

    [TestMethod]
    public async Task TheResourceNamesTheServiceItsVersionAndTheEnvironment()
    {
        await using var host = await TestHost.StartAsync();

        var attributes = host.App.Services.GetRequiredService<TracerProvider>().GetResource().Attributes.ToDictionary(pair => pair.Key, pair => pair.Value);

        Assert.AreEqual("test-api", attributes["service.name"]);
        Assert.AreEqual(typeof(TestHost).Assembly.GetName().Version!.ToString(3), attributes["service.version"]);
        Assert.AreEqual("Testing", attributes["deployment.environment.name"]);
        Assert.IsFalse(attributes.ContainsKey("gcp.project_id"));
    }

    [TestMethod]
    public async Task SpansAreExportedOverOtlpWithTheProjectOnTheResourceAndNoGoogleToken()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using var host = await TestHost.StartAsync(Export(receiver));

        using var response = await host.Client.GetAsync("/widget");
        Assert.IsTrue(host.App.Services.GetRequiredService<TracerProvider>().ForceFlush(10000));

        Assert.IsTrue(await Eventually.TrueAsync(() => receiver.Exports.Count > 0));
        var export = receiver.Exports.First();
        Assert.AreEqual("application/x-protobuf", export.ContentType);
        Assert.IsTrue(string.IsNullOrEmpty(export.Authorization), "A collector on this machine gets no Google token.");
        var text = Encoding.Latin1.GetString(export.Body);
        StringAssert.Contains(text, "test-api");
        StringAssert.Contains(text, "gcp.project_id");
        StringAssert.Contains(text, "demo-scpp");
        var traceId = Convert.FromHexString(response.Headers.GetValues("X-Trace-Id").Single());
        Assert.IsGreaterThanOrEqualTo(0, export.Body.AsSpan().IndexOf(traceId), "The exported span has the trace id of the response (as 16 bytes).");
    }

    [TestMethod]
    public async Task ExportsThroughTheRealExporterCarryTheServiceAccountsToken()
    {
        var metadata = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { access_token = "service-account-token", expires_in = 3600 }),
        });
        await using var receiver = await OtlpReceiver.StartAsync("Bearer service-account-token");
        await using var host = await TestHost.StartAsync(Export(receiver), metadataServer: metadata);

        using var response = await host.Client.GetAsync("/widget");
        host.App.Services.GetRequiredService<TracerProvider>().ForceFlush(10000);

        Assert.IsTrue(await Eventually.TrueAsync(() => receiver.Exports.Any(export => export.Authorization == "Bearer service-account-token")),
            "The exporter sends synchronously; that path must be signed too.");
        Assert.IsTrue(receiver.Exports.All(export => export.Authorization == "Bearer service-account-token"), "No export went out unsigned.");
        Assert.IsGreaterThan(0, metadata.Calls);
    }

    [TestMethod]
    public async Task SpansStillWaitingWhenTheHostStopsAreSent()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using var host = await TestHost.StartAsync(Export(receiver));
        using var response = await host.Client.GetAsync("/widget");

        await host.App.StopAsync();

        Assert.IsGreaterThan(0, receiver.Exports.Count);
    }

    [TestMethod]
    public async Task NothingIsSentWhenExportIsOff()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using var host = await TestHost.StartAsync(builder =>
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Telemetry:Endpoint"] = receiver.Endpoint }));

        using var response = await host.Client.GetAsync("/widget");
        await host.App.StopAsync();

        Assert.IsEmpty(receiver.Exports);
    }

    [TestMethod]
    public async Task CallsToTheCollectorAreNotTracedButOtherOutgoingCallsAre()
    {
        var spans = new List<Activity>();
        await using var receiver = await OtlpReceiver.StartAsync();
        await using var host = await TestHost.StartAsync(Export(receiver), spans: spans);

        using var toCollector = await host.Client.GetAsync($"/call?url={Uri.EscapeDataString(receiver.Address + "/other")}");
        using var toSelf = await host.Client.GetAsync($"/call?url={Uri.EscapeDataString(host.Address + "/widget")}");

        Assert.IsTrue(await Eventually.TrueAsync(() => Snapshot(spans).Any(span => span.Kind == ActivityKind.Client && Equals(span.GetTagItem("server.port"), new Uri(host.Address).Port))),
            "Outgoing calls are traced.");
        Assert.IsFalse(Snapshot(spans).Any(span => span.Kind == ActivityKind.Client && Equals(span.GetTagItem("server.port"), receiver.Port)),
            "Calls to the collector are not.");
    }
}
