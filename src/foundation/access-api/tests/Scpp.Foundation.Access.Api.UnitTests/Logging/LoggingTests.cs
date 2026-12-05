using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Scpp.Foundation.Access.Api.Logging;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Serilog.Core;
using Serilog.Events;

namespace Scpp.Foundation.Access.Api.UnitTests.Logging;

[TestClass]
public sealed class LoggingTests
{
    [TestMethod]
    public async Task MicrosoftLoggerPreservesStructuredPropertiesScopeAndException()
    {
        var sink = new CollectingSink();
        var builder = CreateBuilder(sink);
        builder.AddApiLogging();
        await using var app = builder.Build();
        var logger = app.Services.GetRequiredService<ILogger<LoggingTests>>();
        var exception = new InvalidOperationException("Test failure");

        using (logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = "test-operation" })) {
            logger.LogError(exception, "Failed operation {Attempt}", 3);
        }

        var logEvent = sink.Events.Single();
        Assert.AreEqual(LogEventLevel.Error, logEvent.Level);
        Assert.AreEqual("Failed operation {Attempt}", logEvent.MessageTemplate.Text);
        Assert.AreEqual(3, ((ScalarValue)logEvent.Properties["Attempt"]).Value);
        Assert.AreEqual("test-operation", ((ScalarValue)logEvent.Properties["OperationId"]).Value);
        Assert.AreEqual(typeof(LoggingTests).FullName, ((ScalarValue)logEvent.Properties["SourceContext"]).Value);
        Assert.AreEqual("Scpp.Foundation.Access.Api", ((ScalarValue)logEvent.Properties["Application"]).Value);
        Assert.AreEqual("Testing", ((ScalarValue)logEvent.Properties["Environment"]).Value);
        Assert.AreSame(exception, logEvent.Exception);
        Assert.IsEmpty(app.Services.GetServices<ILoggerProvider>());
    }

    [TestMethod]
    public async Task DefaultLevelsKeepApplicationInformationAndSuppressFrameworkNoise()
    {
        var sink = new CollectingSink();
        var builder = CreateBuilder(sink);
        builder.AddApiLogging();
        await using var app = builder.Build();
        var factory = app.Services.GetRequiredService<ILoggerFactory>();
        var application = factory.CreateLogger("Application");
        var aspnet = factory.CreateLogger("Microsoft.AspNetCore.Hosting");
        var system = factory.CreateLogger("System.Net.Http.HttpClient");

        application.LogDebug("Hidden debug event");
        application.LogInformation("Visible application event");
        aspnet.LogInformation("Hidden request event");
        system.LogInformation("Hidden system event");
        aspnet.LogWarning("Visible framework warning");
        system.LogWarning("Visible system warning");

        CollectionAssert.AreEqual(
            new[] { "Visible application event", "Visible framework warning", "Visible system warning" },
            sink.Events.Select(logEvent => logEvent.RenderMessage()).ToArray());
    }

    [TestMethod]
    public async Task RequestsUseTheHostLoggerAndRecordMethodPathStatusAndDuration()
    {
        await using var host = await AccessTestHost.StartAsync();

        foreach (var path in new[] { "/", "/missing", "/access-requests" }) {
            using var response = await host.SendAsync(HttpMethod.Get, path);
        }

        var requests = RequestEvents(host.Sink).OrderBy(Path, StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(new[] { "/", "/access-requests", "/missing" }, requests.Select(Path).ToArray());
        // Anonymous callers get 401 for unknown paths as well: they learn nothing about which routes exist.
        CollectionAssert.AreEqual(new[] { 200, 401, 401 },
            requests.Select(logEvent => (int)((ScalarValue)logEvent.Properties["StatusCode"]).Value!).ToArray());
        foreach (var logEvent in requests) {
            Assert.AreEqual("GET", ((ScalarValue)logEvent.Properties["RequestMethod"]).Value);
            Assert.IsGreaterThanOrEqualTo(0d, (double)((ScalarValue)logEvent.Properties["Elapsed"]).Value!);
            Assert.AreEqual("Testing", ((ScalarValue)logEvent.Properties["Environment"]).Value);
        }
    }

    [TestMethod]
    public async Task RejectedTokensLogOnlyTheReasonAndNothingFromTheRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        var expired = TestTokens.Create(new TokenSpec { Email = "private.person@scpp.nl", NotBefore = TimeSpan.FromHours(-1), Lifetime = TimeSpan.FromMinutes(5) });
        var accepted = TestTokens.Create(new TokenSpec { Email = "private.person@scpp.nl", Permissions = [AccessTestHost.ManagePermission] });

        using var first = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", expired);
        using var second = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", accepted, json: AccessTestHost.SubmitBody);

        var rejection = host.Sink.Events.Single(logEvent => logEvent.MessageTemplate.Text == "Bearer token rejected with {FailureType}");
        Assert.AreEqual(LogEventLevel.Information, rejection.Level);
        var everything = string.Join('\n', host.Sink.Events.Select(Describe));
        foreach (var secret in new[] { expired, accepted, "private.person@scpp.nl", "Opruimen na de kerstmarkt", "Veel plezier", "Bearer eyJ" }) {
            Assert.DoesNotContain(secret, everything);
        }
    }

    private static IEnumerable<LogEvent> RequestEvents(CollectingSink sink) =>
        sink.Events.Where(logEvent => logEvent.Properties.TryGetValue("SourceContext", out var source) &&
            ((ScalarValue)source).Value?.ToString() == "Serilog.AspNetCore.RequestLoggingMiddleware");

    private static string Path(LogEvent logEvent) => ((ScalarValue)logEvent.Properties["RequestPath"]).Value!.ToString()!;

    private static string Describe(LogEvent logEvent) =>
        logEvent.RenderMessage() + " " + string.Join(' ', logEvent.Properties.Select(pair => $"{pair.Key}={pair.Value}")) + " " + logEvent.Exception;

    private static WebApplicationBuilder CreateBuilder(CollectingSink sink)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(AccessApi).Assembly.GetName().Name,
            EnvironmentName = "Testing",
        });
        builder.Services.AddSingleton<ILogEventSink>(sink);
        return builder;
    }
}
