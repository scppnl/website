using OpenTelemetry.Trace;

namespace Scpp.Shared.Api.Hosting.Telemetry;

/// <summary>
/// Sends the spans still waiting when the host stops. It runs while the HTTP client of the exporter still works; Cloud Run gives a
/// container ten seconds after SIGTERM.
/// </summary>
internal sealed class TelemetryFlushService(TracerProvider provider) : IHostedService
{
    private const int FlushTimeoutMilliseconds = 5000;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        provider.ForceFlush(FlushTimeoutMilliseconds);
        return Task.CompletedTask;
    }
}
