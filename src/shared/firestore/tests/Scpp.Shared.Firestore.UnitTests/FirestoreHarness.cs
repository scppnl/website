using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Scpp.Shared.Firestore.UnitTests;

/// <summary>The library registered the way an API registers it, with Google's servers replaced by stubs.</summary>
internal sealed class FirestoreHarness : IDisposable
{
    internal static readonly DateTimeOffset Start = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    internal const string TokenReply = """{"access_token":"token-1","expires_in":3600}""";

    private readonly ServiceProvider provider;

    internal FirestoreHarness(Func<RecordedRequest, HttpResponseMessage> firestore, Func<RecordedRequest, HttpResponseMessage>? metadata = null,
        string? emulator = null)
    {
        Clock = new FakeClock(Start);
        Rest = new StubHandler(firestore);
        Metadata = new StubHandler(metadata ?? (_ => StubHandler.Json(System.Net.HttpStatusCode.OK, TokenReply)));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Test:Firestore:ProjectId"] = "scpp-test-project",
            ["Test:Firestore:EmulatorHost"] = emulator,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new TestEnvironment(emulator is null ? "Production" : "Development"));
        services.AddFirestore("Test:Firestore");
        services.AddHttpClient(FirestoreClients.Rest).ConfigurePrimaryHttpMessageHandler(() => Rest);
        services.AddHttpClient(FirestoreClients.Metadata).ConfigurePrimaryHttpMessageHandler(() => Metadata);
        provider = services.BuildServiceProvider();
    }

    internal FakeClock Clock { get; }
    internal StubHandler Rest { get; }
    internal StubHandler Metadata { get; }
    internal FirestoreSettings Settings => provider.GetRequiredService<FirestoreSettings>();
    internal FirestoreClient Client => provider.GetRequiredService<FirestoreClient>();

    public void Dispose() => provider.Dispose();
}
