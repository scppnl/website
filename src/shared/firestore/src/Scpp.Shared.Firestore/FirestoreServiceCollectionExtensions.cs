using Microsoft.Extensions.DependencyInjection.Extensions;
using Scpp.Shared.Api.Hosting.Google;

namespace Scpp.Shared.Firestore;

public static class FirestoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="FirestoreSettings"/> (loaded now, so a missing project id stops the API from starting), the named
    /// HTTP clients and one <see cref="FirestoreClient"/> with its token cache. The HTTP clients never follow redirects.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="environment">The host environment.</param>
    /// <param name="section">The API's configuration section, for example <c>Booking:Firestore</c>.</param>
    public static IServiceCollection AddFirestore(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment, string section)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(FirestoreSettings.Load(configuration, environment, section));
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
