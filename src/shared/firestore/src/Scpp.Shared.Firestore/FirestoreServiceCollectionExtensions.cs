using Microsoft.Extensions.DependencyInjection.Extensions;
using Scpp.Shared.Api.Hosting.Google;

namespace Scpp.Shared.Firestore;

public static class FirestoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="FirestoreSettings"/>, the named HTTP clients and one <see cref="FirestoreClient"/> with its token
    /// cache. The settings are read from the configuration when first needed, like the rest of an API's registrations, so a test
    /// can still change the configuration and replace the HTTP transport after this has run. A missing or malformed project id
    /// still stops the host from starting: a hosted service reads the settings first. The HTTP clients never follow redirects.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The API's configuration section, for example <c>Booking:Firestore</c>.</param>
    public static IServiceCollection AddFirestore(this IServiceCollection services, string section)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(provider => FirestoreSettings.Load(
            provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<IHostEnvironment>(), section));
        services.AddHostedService<FirestoreSettingsCheck>();
        services.AddHttpClient(FirestoreClients.Rest, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient(FirestoreClients.Metadata, client => client.Timeout = TimeSpan.FromSeconds(5))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddSingleton(provider => new MetadataAccessTokenSource(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(FirestoreClients.Metadata),
            FirestoreClient.DatastoreScope, provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<FirestoreClient>();
        return services;
    }
}
