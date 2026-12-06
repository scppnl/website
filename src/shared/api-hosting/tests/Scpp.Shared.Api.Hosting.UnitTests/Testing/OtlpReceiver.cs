using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Scpp.Shared.Api.Hosting.UnitTests.Testing;

/// <summary>A local stand-in for an OTLP/HTTP collector: it keeps what is posted to <c>/v1/traces</c>.</summary>
public sealed class OtlpReceiver : IAsyncDisposable
{
    private readonly WebApplication app;
    private readonly List<ReceivedExport> exports;

    private OtlpReceiver(WebApplication app, List<ReceivedExport> exports)
    {
        this.app = app;
        this.exports = exports;
        Address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
    }

    public string Address { get; }

    public string Endpoint => $"{Address}/v1/traces";

    public int Port => new Uri(Address).Port;

    public IReadOnlyList<ReceivedExport> Exports
    {
        get
        {
            lock (exports) {
                return [.. exports];
            }
        }
    }

    /// <param name="requiredAuthorization">When given, an export without exactly this <c>Authorization</c> header is answered with 401.</param>
    public static async Task<OtlpReceiver> StartAsync(string? requiredAuthorization = null)
    {
        var received = new List<ReceivedExport>();
        var builder = WebApplication.CreateSlimBuilder(["--urls", "http://127.0.0.1:0"]);
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapPost("/v1/traces", async (HttpContext context) =>
        {
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body);
            lock (received) {
                received.Add(new ReceivedExport(context.Request.ContentType, context.Request.Headers.Authorization, body.ToArray()));
            }

            return requiredAuthorization is null || context.Request.Headers.Authorization == requiredAuthorization
                ? TypedResults.Ok()
                : (IResult)TypedResults.Unauthorized();
        });
        app.MapGet("/other", () => "ok");
        await app.StartAsync();
        return new OtlpReceiver(app, received);
    }

    public async ValueTask DisposeAsync() => await app.DisposeAsync();
}
