using System.Net;
using Scpp.Shared.Gmail.UnitTests.Testing;

namespace Scpp.Shared.Gmail.UnitTests;

[TestClass]
public sealed class GmailTokenProviderTests
{
    [TestMethod]
    public async Task SendsTheCredentialsFormEncodedToGoogle()
    {
        using var stub = new GmailHttpStub();
        using var tokens = new GmailTokenProvider(stub, Credentials.Sample(), new TestClock());
        Assert.AreEqual("access", await tokens.GetTokenAsync(CancellationToken.None));
        var request = stub.Requests.Single();
        Assert.AreEqual("https://oauth2.googleapis.com/token", request.Url);
        Assert.AreEqual("grant_type=refresh_token&client_id=client%2Bid&client_secret=secret%26&refresh_token=refresh%2F", request.Body);
    }

    [TestMethod]
    public async Task RefreshIsCachedAcrossConcurrentCallersAndRenewedBeforeExpiry()
    {
        using var stub = new GmailHttpStub();
        var clock = new TestClock();
        using var tokens = new GmailTokenProvider(stub, Credentials.Sample(), clock);
        stub.Respond = async (_, _) => {
            await Task.Yield();
            return new(HttpStatusCode.OK) { Content = new StringContent(stub.OAuthResponse) };
        };
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => tokens.GetTokenAsync(CancellationToken.None)));
        Assert.HasCount(1, stub.Requests);
        clock.Now = clock.Now.AddSeconds(3541);
        await tokens.GetTokenAsync(CancellationToken.None);
        Assert.HasCount(2, stub.Requests);
    }

    [TestMethod]
    public async Task DelayedUnauthorizedResponseCannotEvictANewerCachedToken()
    {
        using var stub = new GmailHttpStub();
        using var tokens = new GmailTokenProvider(stub, Credentials.Sample(), new TestClock());
        var old = await tokens.GetTokenAsync(CancellationToken.None);
        await tokens.InvalidateAsync(old, CancellationToken.None);
        stub.OAuthResponse = "{\"access_token\":\"renewed\",\"expires_in\":3600,\"token_type\":\"Bearer\"}";
        Assert.AreEqual("renewed", await tokens.GetTokenAsync(CancellationToken.None));
        await tokens.InvalidateAsync(old, CancellationToken.None);
        Assert.AreEqual("renewed", await tokens.GetTokenAsync(CancellationToken.None));
        Assert.HasCount(2, stub.Requests);
    }
}
