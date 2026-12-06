using System.Text.Json;
using Scpp.Shared.Api.Hosting.UnitTests.Testing;

namespace Scpp.Shared.Api.Hosting.UnitTests.Responses;

[TestClass]
public sealed class TraceTests
{
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    [TestMethod]
    public async Task TheBodyAndTheHeaderCarryTheTraceIdOfTheIncomingTraceparent()
    {
        await using var host = await TestHost.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/widget");
        request.Headers.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");

        using var response = await host.Client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(TraceId, body.RootElement.GetProperty("trace").GetProperty("traceId").GetString());
        Assert.AreEqual(TraceId, response.Headers.GetValues("X-Trace-Id").Single());
    }

    [TestMethod]
    public async Task ARequestWithoutTraceparentStillGetsAW3cTraceId()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/widget");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var traceId = body.RootElement.GetProperty("trace").GetProperty("traceId").GetString()!;

        Assert.AreEqual(32, traceId.Length);
        Assert.IsTrue(traceId.All(char.IsAsciiHexDigitLower), traceId);
        Assert.AreEqual(traceId, response.Headers.GetValues("X-Trace-Id").Single());
    }

    [TestMethod]
    public async Task EveryRequestGetsItsOwnTraceId()
    {
        await using var host = await TestHost.StartAsync();

        var first = (await host.Client.GetAsync("/widget")).Headers.GetValues("X-Trace-Id").Single();
        var second = (await host.Client.GetAsync("/widget")).Headers.GetValues("X-Trace-Id").Single();

        Assert.AreNotEqual(first, second);
    }

    [TestMethod]
    public async Task ResponsesThatAreNotEnvelopedStillCarryTheHeader()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/");

        Assert.AreEqual("Test API", await response.Content.ReadAsStringAsync());
        Assert.AreEqual(32, response.Headers.GetValues("X-Trace-Id").Single().Length);
    }

    [TestMethod]
    public async Task ATraceThatIsNotSampledStillGetsATraceIdBecauseTracingCannotBeSwitchedOffByAClient()
    {
        await using var host = await TestHost.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/widget");
        request.Headers.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-00");

        using var response = await host.Client.SendAsync(request);

        Assert.AreEqual(TraceId, response.Headers.GetValues("X-Trace-Id").Single());
    }

    [TestMethod]
    public async Task LogEventsOfARequestCarryItsTraceId()
    {
        await using var host = await TestHost.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/widget");
        request.Headers.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");

        using var response = await host.Client.SendAsync(request);

        var logged = host.Logs.Events.Single(logEvent => logEvent.Properties.ContainsKey("RequestPath"));
        Assert.AreEqual(TraceId, logged.TraceId?.ToHexString());
    }
}
