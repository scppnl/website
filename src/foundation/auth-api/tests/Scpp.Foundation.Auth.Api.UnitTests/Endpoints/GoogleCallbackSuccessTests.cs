using System.Net;
using Scpp.Foundation.Auth.Api.Configuration;
using Scpp.Foundation.Auth.Api.Sessions;
using Scpp.Foundation.Auth.Api.UnitTests.Testing;

namespace Scpp.Foundation.Auth.Api.UnitTests.Endpoints;

[TestClass]
public sealed class GoogleCallbackSuccessTests
{
    [TestMethod]
    [DataRow("member@scpp.nl", "scpp.nl")]
    [DataRow("Member@Scpp.NL", "scpp.nl")]
    [DataRow("beheer@blokhutdewildert.nl", "scpp.nl")]
    [DataRow("beheer@blokhutdewildert.nl", "blokhutdewildert.nl")]
    public async Task AllowedWorkspaceAccountIsRedirectedToThePostSignInPage(string email, string hostedDomain)
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SignInAsync(new IdTokenClaims { Email = email, HostedDomain = hostedDomain });

        Assert.AreEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.AreEqual("https://frontend.example.org/beheer", response.Headers.Location!.AbsoluteUri);
        Assert.IsNotNull(ResponseCookies.Value(response, AuthCookies.Session));
    }

    [TestMethod]
    public async Task SessionCookieIsHostOnlySecureHttpOnlyLaxAndEightHoursLong()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SignInAsync();

        var header = ResponseCookies.Header(response, AuthCookies.Session)!.ToLowerInvariant();
        Assert.Contains("; secure", header);
        Assert.Contains("; httponly", header);
        Assert.Contains("; samesite=lax", header);
        Assert.Contains("; path=/", header);
        Assert.DoesNotContain("domain=", header);
        Assert.Contains("expires=sat, 21 nov 2026 20:00:00 gmt", header);
    }

    [TestMethod]
    public async Task FlowCookieIsClearedAndResponseIsNotCacheableOrReferred()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SignInAsync();

        Assert.IsTrue(ResponseCookies.IsDeleted(response, AuthCookies.Flow));
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        Assert.AreEqual("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [TestMethod]
    public async Task CodeExchangeCarriesTheSecretRedirectUriAndVerifier()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SignInAsync();

        Assert.IsTrue(host.Google.TokenRequests.TryPeek(out var request));
        Assert.AreEqual(AuthTestHost.AuthorizationCode, request["code"]);
        Assert.AreEqual("authorization_code", request["grant_type"]);
        Assert.AreEqual(AuthTestHost.ClientId, request["client_id"]);
        Assert.AreEqual(AuthTestHost.ClientSecret, request["client_secret"]);
        Assert.AreEqual("https://auth.example.org/auth/google/callback", request["redirect_uri"]);
        Assert.HasCount(43, request["code_verifier"]);
    }

    [TestMethod]
    public async Task IdTokenWithMatchingAuthorizedPartyIsAccepted()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SignInAsync(new IdTokenClaims { AuthorizedParty = AuthTestHost.ClientId });

        Assert.AreEqual("https://frontend.example.org/beheer", response.Headers.Location!.AbsoluteUri);
    }

    [TestMethod]
    [DataRow("/")]
    [DataRow("/gebouw")]
    [DataRow("/ligging")]
    [DataRow("/tarieven")]
    [DataRow("/reserveren")]
    [DataRow("/contact")]
    [DataRow("/toegang-aanvragen")]
    [DataRow("/beheer")]
    [DataRow("/beheer/toegangsaanvragen")]
    [DataRow("/beheer/toegangsbeleid")]
    [DataRow("/beheer/reserveringen")]
    public async Task EveryWhitelistedPageIsAnAcceptedLandingPage(string page)
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.CompleteAsync(await host.StartSignInAsync($"?return={page}"));

        Assert.AreEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.AreEqual("https://frontend.example.org" + page, response.Headers.Location!.AbsoluteUri);
        Assert.IsNotNull(ResponseCookies.Value(response, AuthCookies.Session));
    }

    [TestMethod]
    public void TheWhitelistHoldsExactlyThePagesOfTheSite()
    {
        string[] pages =
        [
            "/", "/gebouw", "/ligging", "/tarieven", "/reserveren", "/contact", "/toegang-aanvragen", "/beheer",
            "/beheer/toegangsaanvragen", "/beheer/toegangsbeleid", "/beheer/reserveringen",
        ];

        CollectionAssert.AreEquivalent(pages, AuthSettings.ReturnPages.ToArray());
    }

    [TestMethod]
    public async Task AnAccessRequestPageIsAnAcceptedLandingPage()
    {
        const string page = "/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09";
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.CompleteAsync(await host.StartSignInAsync($"?return={page}"));

        Assert.AreEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.AreEqual("https://frontend.example.org" + page, response.Headers.Location!.AbsoluteUri);
    }

    [TestMethod]
    [DataRow("/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr0")]
    [DataRow("/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr012")]
    [DataRow("/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr0-")]
    [DataRow("/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr0_")]
    [DataRow("/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr0%")]
    [DataRow("/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr0/")]
    [DataRow("/beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQ?x")]
    [DataRow("/beheer/toegangsaanvragen/..%2F..%2Fgebouw")]
    [DataRow("/beheer/toegangsaanvragen//evil.example.org")]
    [DataRow("/Beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09")]
    [DataRow("/beheer/toegangsaanvragen/ÀbCdEfGhIjKlMnOpQr09")]
    [DataRow("//beheer/toegangsaanvragen/AbCdEfGhIjKlMnOpQr09")]
    public void AnythingThatIsNotAnAccessRequestPageIsNotAnAcceptedReturnPath(string value)
    {
        Assert.IsNull(AuthSettings.AllowedReturnPath(value));
    }

    [TestMethod]
    public async Task AReservationPageIsAnAcceptedLandingPage()
    {
        const string page = "/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f";
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.CompleteAsync(await host.StartSignInAsync($"?return={page}"));

        Assert.AreEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.AreEqual("https://frontend.example.org" + page, response.Headers.Location!.AbsoluteUri);
        Assert.IsNotNull(ResponseCookies.Value(response, AuthCookies.Session));
    }

    [TestMethod]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f")]
    [DataRow("/beheer/reserveringen/00000000-0000-0000-0000-000000000000")]
    [DataRow("/beheer/reserveringen/ffffffff-ffff-ffff-ffff-ffffffffffff")]
    public void AReservationPageIsAnAcceptedReturnPath(string value)
    {
        Assert.AreEqual(value, AuthSettings.AllowedReturnPath(value));
    }

    [TestMethod]
    [DataRow("/beheer/reserveringen/")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f0")]
    [DataRow("/beheer/reserveringen/0F8B2C1E-4D3A-4B6C-9E7F-1A2B3C4D5E6F")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6F")]
    [DataRow("/beheer/reserveringen/0f8b2c1e4d3a4b6c9e7f1a2b3c4d5e6f")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6g")]
    [DataRow("/beheer/reserveringen/0f8b2c1-e4d3a-4b6c-9e7f-1a2b3c4d5e6f")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f1-a2b3c4d5e6f")]
    [DataRow("/beheer/reserveringen/0f8b2c1e_4d3a_4b6c_9e7f_1a2b3c4d5e6f")]
    [DataRow("/beheer/reserveringen/{0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6}")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f/")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f?x")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f#x")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e%6f")]
    [DataRow("/beheer/reserveringen/..%2F..%2Fgebouw")]
    [DataRow("/beheer/reserveringen//evil.example.org")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6\u0663")]
    [DataRow("/Beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f")]
    [DataRow("//beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f")]
    [DataRow("/beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f\n")]
    [DataRow(" /beheer/reserveringen/0f8b2c1e-4d3a-4b6c-9e7f-1a2b3c4d5e6f")]
    public void AnythingThatIsNotAReservationPageIsNotAnAcceptedReturnPath(string value)
    {
        Assert.IsNull(AuthSettings.AllowedReturnPath(value));
    }

    [TestMethod]
    public async Task ReturnPageCanBeCombinedWithTheAccountPicker()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.CompleteAsync(await host.StartSignInAsync("?prompt=select_account&return=/tarieven"));

        Assert.AreEqual("https://frontend.example.org/tarieven", response.Headers.Location!.AbsoluteUri);
    }

    [TestMethod]
    [DataRow("?return=https://evil.example/")]
    [DataRow("?return=https://frontend.example.org/tarieven")]
    [DataRow("?return=//evil.example")]
    [DataRow("?return=%2F%2Fevil.example")]
    [DataRow("?return=/%2Fevil.example")]
    [DataRow("?return=/\\evil.example")]
    [DataRow("?return=evil.example")]
    [DataRow("?return=tarieven")]
    [DataRow("?return=javascript:alert(1)")]
    [DataRow("?return=/tarieven%3Fx%3D1")]
    [DataRow("?return=/tarieven%23top")]
    [DataRow("?return=/tarieven/../contact")]
    [DataRow("?return=/tarieven%0d%0aSet-Cookie:x=1")]
    [DataRow("?return=/tarieven%20")]
    [DataRow("?return=/Tarieven")]
    [DataRow("?return=/TARIEVEN")]
    [DataRow("?return=/tarieven/")]
    [DataRow("?return=/beheer/")]
    [DataRow("?return=/toegang-aanvragen%2F")]
    [DataRow("?return=/onbekend")]
    [DataRow("?return=/404")]
    [DataRow("?return=/inloggen")]
    [DataRow("?return=/inloggen/geen-toegang")]
    [DataRow("?return=/tarieven&return=/contact")]
    [DataRow("?return=")]
    public async Task EverythingElseLeavesTheDefaultLandingPage(string query)
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.CompleteAsync(await host.StartSignInAsync(query));

        Assert.AreEqual("https://frontend.example.org/beheer", response.Headers.Location!.AbsoluteUri);
    }

    [TestMethod]
    public async Task ReturnPageIsOnlyUsedByTheAttemptThatAskedForIt()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var asked = await host.CompleteAsync(await host.StartSignInAsync("?return=/toegang-aanvragen"));
        using var plain = await host.SignInAsync();

        Assert.AreEqual("https://frontend.example.org/toegang-aanvragen", asked.Headers.Location!.AbsoluteUri);
        Assert.AreEqual("https://frontend.example.org/beheer", plain.Headers.Location!.AbsoluteUri);
    }

    [TestMethod]
    public async Task ReturnPageDoesNotChangeWhereRefusedSignInsGo()
    {
        await using var host = await AuthTestHost.StartAsync();
        var denied = await host.StartSignInAsync("?return=/toegang-aanvragen");
        var cancelled = await host.StartSignInAsync("?return=/toegang-aanvragen");

        using var wrongDomain = await host.CompleteAsync(denied, new IdTokenClaims { Email = "x@evil.example", HostedDomain = "evil.example" });
        using var badState = await host.CompleteAsync(cancelled, state: "not-the-state");

        Assert.AreEqual("https://frontend.example.org/inloggen/geen-toegang", wrongDomain.Headers.Location!.AbsoluteUri);
        Assert.AreEqual("https://frontend.example.org/inloggen", badState.Headers.Location!.AbsoluteUri);
        Assert.IsNull(ResponseCookies.Value(wrongDomain, AuthCookies.Session));
    }

    [TestMethod]
    public async Task IssuerWithoutSchemeIsAccepted()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SignInAsync(new IdTokenClaims { Issuer = "accounts.google.com" });

        Assert.AreEqual("https://frontend.example.org/beheer", response.Headers.Location!.AbsoluteUri);
    }
}
