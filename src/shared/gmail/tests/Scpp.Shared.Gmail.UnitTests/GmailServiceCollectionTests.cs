using Microsoft.Extensions.DependencyInjection;
using Scpp.Shared.Gmail.UnitTests.Testing;

namespace Scpp.Shared.Gmail.UnitTests;

[TestClass]
public sealed class GmailServiceCollectionTests
{
    [TestMethod]
    public async Task RegistrationsSendThroughTheNamedClientsAndShareOneTokenCache()
    {
        using var oauth = new GmailHttpStub();
        using var gmail = new GmailHttpStub();
        var services = new ServiceCollection();
        services.AddGmail(_ => Credentials.Sample());
        // Only the transports are replaced: a missing production registration would still fail here.
        services.AddHttpClient(GmailClients.OAuth).ConfigurePrimaryHttpMessageHandler(() => oauth);
        services.AddHttpClient(GmailClients.Send).ConfigurePrimaryHttpMessageHandler(() => gmail);
        await using var provider = services.BuildServiceProvider();

        Assert.IsTrue((await provider.GetRequiredService<GmailSender>().SendAsync("one", CancellationToken.None)).Accepted);
        Assert.IsTrue((await provider.GetRequiredService<GmailSender>().SendAsync("two", CancellationToken.None)).Accepted);

        Assert.HasCount(1, oauth.Requests, "Senders must share the singleton token cache.");
        Assert.AreEqual("https://oauth2.googleapis.com/token", oauth.Requests.Single().Url);
        Assert.HasCount(2, gmail.Requests);
        Assert.IsTrue(gmail.Requests.All(request =>
            request.Url == "https://gmail.googleapis.com/gmail/v1/users/me/messages/send" && request.Authorization == "Bearer access"));
    }
}
