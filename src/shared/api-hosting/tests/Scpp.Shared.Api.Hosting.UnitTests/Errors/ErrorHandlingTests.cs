using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Scpp.Shared.Api.Hosting.UnitTests.Testing;
using Serilog.Events;

namespace Scpp.Shared.Api.Hosting.UnitTests.Errors;

[TestClass]
public sealed class ErrorHandlingTests
{
    [TestMethod]
    public async Task AnUnhandledExceptionIsAnInternalErrorWithoutAWordOfTheException()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/boom");
        var text = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(text);

        Assert.AreEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.AreEqual("internal-error", body.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual(500, body.RootElement.GetProperty("error").GetProperty("status").GetInt32());
        Assert.DoesNotContain("secret detail", text);
        Assert.DoesNotContain("jan@example.nl", text);
        Assert.AreEqual(body.RootElement.GetProperty("trace").GetProperty("traceId").GetString(), response.Headers.GetValues("X-Trace-Id").Single());
    }

    [TestMethod]
    public async Task AClientThatLeavesAfterTheHeadersWentOutIsNotLoggedAsAServerError()
    {
        await using var host = await TestHost.StartAsync();

        try {
            using var response = await host.Client.GetAsync("/abort-after-start", HttpCompletionOption.ResponseHeadersRead);
            await response.Content.ReadAsStringAsync();
        } catch (HttpRequestException) {
            // The server dropped the connection, as the test intends.
        }

        Assert.IsTrue(await Eventually.TrueAsync(() => host.Logs.Events.Any(logEvent => logEvent.RenderMessage().Contains("/abort-after-start"))),
            "The request is logged when it ends.");
        Assert.IsFalse(host.Logs.Events.Any(logEvent => logEvent.Exception is not null || logEvent.Level >= LogEventLevel.Error),
            "Cancelling a started response is not an error.");
    }

    [TestMethod]
    public async Task TheExceptionIsLoggedOnceWithTheMethodAndThePath()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/boom");

        var logged = host.Logs.Events.Single(logEvent => logEvent.Exception is InvalidOperationException);
        Assert.AreEqual(LogEventLevel.Error, logged.Level);
        Assert.AreEqual("Unhandled exception for {Method} {Path}", logged.MessageTemplate.Text);
        Assert.AreEqual("\"GET\"", logged.Properties["Method"].ToString());
        Assert.AreEqual("\"/boom\"", logged.Properties["Path"].ToString());
    }

    [TestMethod]
    public async Task HeadersSetBeforeTheFailureDoNotLeakIntoTheErrorResponse()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/boom-after-header");

        Assert.AreEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.IsNull(response.Headers.Location);
    }

    [TestMethod]
    public async Task AnErrorResponseToACorsRequestKeepsItsCorsHeadersAndExposesTheTraceId()
    {
        await using var host = await TestHost.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/boom");
        request.Headers.Add("Origin", "https://site.example");

        using var response = await host.Client.SendAsync(request);

        Assert.AreEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.AreEqual("https://site.example", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.AreEqual("X-Trace-Id", response.Headers.GetValues("Access-Control-Expose-Headers").Single());
    }

    [TestMethod]
    public async Task AnUnknownPathIsNotFoundInTheEnvelope()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/nowhere");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual("not-found", body.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual("application/json; charset=utf-8", response.Content.Headers.ContentType!.ToString());
    }

    [TestMethod]
    public async Task AWrongMethodIsMethodNotAllowedAndKeepsItsAllowHeader()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.PutAsync("/widgets", new StringContent("{}", Encoding.UTF8, "application/json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.AreEqual("method-not-allowed", body.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.IsTrue(response.Content.Headers.Allow.Contains("GET"));
    }

    [TestMethod]
    public async Task AnUnsupportedContentTypeIsAnEnvelope()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.PostAsync("/widget", new StringContent("name=cog", Encoding.UTF8, "text/plain"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.AreEqual("unsupported-media-type", body.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [TestMethod]
    [DataRow("Testing")]
    [DataRow("Development")]
    public async Task MalformedJsonIsABadRequestInTheEnvelopeWhetherOrNotTheFrameworkThrows(string environment)
    {
        await using var host = await TestHost.StartAsync(environment: environment);

        using var response = await host.Client.PostAsync("/widget", new StringContent("{not json", Encoding.UTF8, "application/json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual("bad-request", body.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [TestMethod]
    public async Task AChallengeWithoutABodyKeepsItsHeaderAndGainsTheEnvelope()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/challenge");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.AreEqual(new AuthenticationHeaderValue("Bearer"), response.Headers.WwwAuthenticate.Single());
        Assert.AreEqual("unauthorized", body.RootElement.GetProperty("error").GetProperty("code").GetString());
    }
}
