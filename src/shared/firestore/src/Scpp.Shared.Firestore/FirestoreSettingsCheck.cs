namespace Scpp.Shared.Firestore;

/// <summary>Reads the settings when the host starts, so that a missing project id is a startup failure and not a failure of the first request.</summary>
internal sealed class FirestoreSettingsCheck(FirestoreSettings settings) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
