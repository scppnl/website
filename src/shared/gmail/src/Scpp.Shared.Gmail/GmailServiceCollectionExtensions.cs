using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Scpp.Shared.Gmail;

public static class GmailServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="GmailSender"/> and the one <see cref="GmailTokenProvider"/> behind it. The credentials are read from
    /// the container when first needed, so a test can still change the configuration after this has run. Both HTTP clients have no
    /// timeout of their own (the sender applies one deadline) and follow no redirects.
    /// </summary>
    public static IServiceCollection AddGmail(this IServiceCollection services, Func<IServiceProvider, GmailCredentials> credentials)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(provider => new GmailTokenProvider(
            provider.GetRequiredService<IHttpClientFactory>(), credentials(provider), provider.GetRequiredService<TimeProvider>()));
        services.AddHttpClient(GmailClients.OAuth, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient<GmailSender>(GmailClients.Send, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        return services;
    }
}
