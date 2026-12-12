using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Trace;
using Scpp.Shared.Api.Hosting.Hosting;
using Scpp.Shared.Api.Hosting.Logging;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Api.Hosting.Telemetry;
using Scpp.Shared.Api.Hosting.Tracing;
using Serilog.Core;

namespace Scpp.Shared.Api.Hosting.UnitTests.Testing;

/// <summary>
/// An API built the way the real ones are: logging, telemetry, request logging, the hosting middleware, then the endpoints.
/// </summary>
public static class TestHost
{
    public static async Task<RunningHost> StartAsync(
        Action<WebApplicationBuilder>? configure = null, string environment = "Testing", ICollection<Activity>? spans = null,
        HttpMessageHandler? metadataServer = null)
    {
        var sink = new CollectingSink();
        var builder = WebApplication.CreateSlimBuilder(["--urls", "http://127.0.0.1:0", "--environment", environment]);
        builder.AddApiLogging();
        builder.Services.AddSingleton<ILogEventSink>(sink);
        builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, TestJsonContext.Default));
        builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
            .WithOrigins("https://site.example").WithMethods("GET", "POST").WithHeaders("Content-Type").WithExposedHeaders(ApiHeaders.TraceId)));
        builder.Services.AddHttpClient();
        configure?.Invoke(builder);
        builder.AddApiTelemetry("test-api", typeof(TestHost).Assembly, metadataServer is null ? null : new TelemetryAuthentication(metadataServer));
        if (spans is not null) {
            builder.Services.ConfigureOpenTelemetryTracerProvider((_, tracing) => tracing.AddInMemoryExporter(spans));
        }

        var app = builder.Build();
        app.UseApiRequestLogging();
        app.UseApiHosting();
        app.UseCors();
        MapEndpoints(app);
        await app.StartAsync();
        return new RunningHost(app, sink);
    }

    private static void MapEndpoints(WebApplication app)
    {
        app.MapGet("/", () => "Test API");
        app.MapGet("/widget", () => ApiResults.Ok(new Widget("sprocket"), TestJsonContext.Default.ApiResponseWidget));
        app.MapGet("/widgets", () => ApiResults.Ok<Widget[]>([new Widget("a"), new Widget("b")], TestJsonContext.Default.ApiResponseWidgetArray));
        app.MapPost("/widget", (Widget widget) =>
            ApiResults.Created($"/widget/{widget.Name}", widget, TestJsonContext.Default.ApiResponseWidget));
        app.MapGet("/empty", () => ApiResults.Empty());
        app.MapGet("/invalid", () => ApiResults.Validation(new Dictionary<string, string[]> { ["name"] = ["Enter a name."] }));
        app.MapGet("/taken", () => ApiResults.Error(StatusCodes.Status409Conflict, "slot-unavailable", "That is taken.",
            new Dictionary<string, string[]> { ["dayparts"] = ["ochtend"] }));
        app.MapGet("/missing", () => ApiResults.NotFound());
        app.MapGet("/conflict", () => ApiResults.Conflict("Somebody else changed it."));
        app.MapGet("/unavailable", () => ApiResults.Unavailable("The mail service is down."));
        app.MapGet("/abort-after-start", async (HttpContext context) =>
        {
            await context.Response.WriteAsync("part of a larger body");
            await context.Response.Body.FlushAsync();
            context.Abort();
            await Task.Delay(Timeout.Infinite, context.RequestAborted);
        });
        app.MapGet("/boom", IResult () => throw new InvalidOperationException("secret detail: jan@example.nl"));
        app.MapGet("/boom-after-header", IResult (HttpContext context) =>
        {
            context.Response.Headers.Location = "/elsewhere";
            throw new InvalidOperationException("secret detail");
        });
        app.MapGet("/challenge", (HttpContext context) =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.WWWAuthenticate = "Bearer";
        });
        app.MapGet("/call", async (IHttpClientFactory clients, string url) =>
        {
            using var client = clients.CreateClient();
            using var response = await client.GetAsync(url);
            return ApiResults.Empty();
        });
    }
}
