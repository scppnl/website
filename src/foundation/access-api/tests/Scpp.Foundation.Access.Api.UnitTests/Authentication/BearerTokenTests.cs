using System.Net;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Authentication;

/// <summary>Only a token the auth API would issue gets in. Every other kind is the same <c>401</c>, never an error.</summary>
[TestClass]
public sealed class BearerTokenTests
{
    private static readonly TokenSpec Manager = new() { Permissions = [AccessTestHost.ManagePermission] };

    [TestMethod]
    public async Task ValidTokenFromTheAuthApiIsAccepted()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", TestTokens.Create(Manager));

        Assert.AreEqual(HttpStatusCode.NotImplemented, response.StatusCode);
        Assert.AreEqual("https://auth.example.org/auth/jwks", host.Jwks.LastRequestUri);
    }

    [TestMethod]
    public async Task TokenThatJustExpiredIsStillWithinTheClockSkew()
    {
        await using var host = await AccessTestHost.StartAsync();
        var token = TestTokens.Create(Manager with { NotBefore = TimeSpan.FromMinutes(-5), Lifetime = TimeSpan.FromSeconds(4 * 60 + 30) });

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", token);

        Assert.AreEqual(HttpStatusCode.NotImplemented, response.StatusCode);
    }

    [TestMethod]
    public async Task TokenFromAnotherIssuerIsRejected() =>
        await AssertRejectedAsync(TestTokens.Create(Manager with { Issuer = "https://evil.example.org" }));

    [TestMethod]
    public async Task TokenForAnotherAudienceIsRejected() =>
        await AssertRejectedAsync(TestTokens.Create(Manager with { Audience = "https://other.example.org" }));

    [TestMethod]
    public async Task ExpiredTokenIsRejected() =>
        await AssertRejectedAsync(TestTokens.Create(Manager with { NotBefore = TimeSpan.FromMinutes(-20), Lifetime = TimeSpan.FromMinutes(5) }));

    [TestMethod]
    public async Task TokenThatIsNotValidYetIsRejected() =>
        await AssertRejectedAsync(TestTokens.Create(Manager with { NotBefore = TimeSpan.FromMinutes(10) }));

    [TestMethod]
    public async Task TokenOfAnotherTypeIsRejected() =>
        await AssertRejectedAsync(TestTokens.Create(Manager with { Type = "JWT" }));

    [TestMethod]
    public async Task TokenSignedWithAKeyTheAuthApiDoesNotPublishIsRejected() =>
        await AssertRejectedAsync(TestTokens.Create(Manager with { SignedWithPublishedKey = false }));

    [TestMethod]
    public async Task TokenSignedWithASharedSecretIsRejected() =>
        await AssertRejectedAsync(TestTokens.SignedWithASharedSecret());

    [TestMethod]
    public async Task UnsignedTokenIsRejected() =>
        await AssertRejectedAsync(TestTokens.Unsigned());

    [TestMethod]
    public async Task TokenWithChangedClaimsIsRejected() =>
        await AssertRejectedAsync(TestTokens.TamperedPayload());

    [TestMethod]
    [DataRow("")]
    [DataRow("not-a-token")]
    [DataRow("a.b.c")]
    [DataRow("....")]
    public async Task MalformedTokenIsRejected(string token) =>
        await AssertRejectedAsync(token);

    [TestMethod]
    [DataRow("Basic bWVtYmVyOnNlY3JldA==")]
    [DataRow("Bearer")]
    [DataRow("Token abc")]
    public async Task OtherAuthorizationHeadersAreRejected(string header)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Get, "/access-requests", header);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task AuthApiThatCannotBeReachedMeansNobodyIsSignedIn()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Jwks.Failure = HttpStatusCode.ServiceUnavailable;

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", TestTokens.Create(Manager));

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task PublishedKeysAreCachedBetweenRequests()
    {
        await using var host = await AccessTestHost.StartAsync();

        for (var attempt = 0; attempt < 3; attempt++) {
            using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", TestTokens.Create(Manager));
            Assert.AreEqual(HttpStatusCode.NotImplemented, response.StatusCode);
        }

        Assert.AreEqual(1, host.Jwks.Requests);
    }

    private static async Task AssertRejectedAsync(string token)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", token);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.AreEqual("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
    }
}
