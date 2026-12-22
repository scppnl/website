using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Scpp.Shared.GoogleGroups;

public static class GoogleGroupsServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="GoogleGroupsClient"/>. Its token source is a type of its own: an API may also register the Firestore
    /// library, whose metadata token source is a singleton with another scope.
    /// </summary>
    public static IServiceCollection AddGoogleGroups(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient(GoogleGroupsClients.Cloud, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.TryAddSingleton<MetadataTokenSource>();
        services.TryAddSingleton(provider => new GoogleGroupsClient(
            provider.GetRequiredService<IHttpClientFactory>(), provider.GetRequiredService<MetadataTokenSource>()));
        return services;
    }
}
