using OpenTelemetry.Trace;

namespace Scpp.Shared.Api.Hosting.Telemetry;

/// <summary>
/// Sends the spans still waiting when the host stops. It runs while the HTTP client of the exporter still works; Cloud Run gives a
/// container ten seconds after SIGTERM. It shuts the tracer provider down instead of flushing it: a flush of the batch processor can
/// return before the export in progress has been sent, a shutdown waits until the queue is empty.
/// </summary>
internal sealed class TelemetryFlushService(TracerProvider provider) : IHostedService
{
    private const int ShutdownTimeoutMilliseconds = 5000;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        provider.Shutdown(ShutdownTimeoutMilliseconds);
        return Task.CompletedTask;
    }
}
