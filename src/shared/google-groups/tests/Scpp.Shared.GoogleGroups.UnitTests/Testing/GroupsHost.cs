using Microsoft.Extensions.DependencyInjection;

namespace Scpp.Shared.GoogleGroups.UnitTests.Testing;

/// <summary>The library as an API registers it, with the transport replaced.</summary>
internal sealed class GroupsHost : IDisposable
{
    private readonly ServiceProvider provider;

    internal GroupsHost()
    {
        var services = new ServiceCollection();
        services.AddGoogleGroups();
        services.AddHttpClient(GoogleGroupsClients.Cloud).ConfigurePrimaryHttpMessageHandler(() => Google);
        provider = services.BuildServiceProvider();
    }

    internal DirectoryStub Google { get; } = new();

    internal GoogleGroupsClient Client => provider.GetRequiredService<GoogleGroupsClient>();

    public void Dispose() => provider.Dispose();
}
