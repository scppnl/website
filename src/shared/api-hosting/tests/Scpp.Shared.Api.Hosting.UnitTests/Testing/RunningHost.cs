using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace Scpp.Shared.Api.Hosting.UnitTests.Testing;

/// <summary>A started host and a client for it.</summary>
public sealed class RunningHost(WebApplication app, CollectingSink logs) : IAsyncDisposable
{
    public WebApplication App { get; } = app;

    public CollectingSink Logs { get; } = logs;

    /// <summary>
    /// A client that sends exactly what a test gives it. Without this, the host's own HTTP client tracing (it runs in this process
    /// too) would replace a test's <c>traceparent</c> with that of the client's span.
    /// </summary>
    public HttpClient Client { get; } = new(new SocketsHttpHandler { ActivityHeadersPropagator = null }) { BaseAddress = new Uri(AddressOf(app)) };

    public string Address => Client.BaseAddress!.ToString().TrimEnd('/');

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.DisposeAsync();
    }

    private static string AddressOf(WebApplication app) =>
        app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
}
