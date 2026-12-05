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
    [DataRow("/toegang-aanvragen")]
    [DataRow("/tarieven")]
    [DataRow("/beheer/toegangsaanvragen")]
    [DataRow("/Toegang-Aanvragen")]
    [DataRow("/toegang-aanvragen/")]
    [DataRow("/pagina_1.v2~x")]
    [DataRow("/inloggen-hulp")]
    [DataRow("/")]
    public async Task AnyPageOfTheFrontendIsAnAcceptedLandingPage(string page)
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.CompleteAsync(await host.StartSignInAsync($"?return={page}"));

        Assert.AreEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.AreEqual("https://frontend.example.org" + page, response.Headers.Location!.AbsoluteUri);
        Assert.IsNotNull(ResponseCookies.Value(response, AuthCookies.Session));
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
    [DataRow("?return=///evil.example")]
    [DataRow("?return=%2F%2Fevil.example")]
    [DataRow("?return=/%2Fevil.example")]
    [DataRow("?return=/\\evil.example")]
    [DataRow("?return=%2F%5Cevil.example")]
    [DataRow("?return=evil.example")]
    [DataRow("?return=tarieven")]
    [DataRow("?return=javascript:alert(1)")]
    [DataRow("?return=/tarieven%3Fx%3D1")]
    [DataRow("?return=/tarieven%23top")]
    [DataRow("?return=/tarieven%2F..%2Fcontact")]
    [DataRow("?return=/tarieven/../contact")]
    [DataRow("?return=/./tarieven")]
    [DataRow("?return=/tarieven//contact")]
    [DataRow("?return=/tarieven%0d%0aSet-Cookie:x=1")]
    [DataRow("?return=/tarieven%20")]
    [DataRow("?return=/tarieven@evil.example")]
    [DataRow("?return=/inloggen")]
    [DataRow("?return=/inloggen/geen-toegang")]
    [DataRow("?return=/Inloggen")]
    [DataRow("?return=/tarieven&return=/contact")]
    [DataRow("?return=")]
    public async Task OtherReturnValuesLeaveTheDefaultLandingPage(string query)
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.CompleteAsync(await host.StartSignInAsync(query));

        Assert.AreEqual("https://frontend.example.org/beheer", response.Headers.Location!.AbsoluteUri);
    }

    [TestMethod]
    public async Task OverlongReturnValuesLeaveTheDefaultLandingPage()
    {
        await using var host = await AuthTestHost.StartAsync();
        var limit = "/" + new string('a', AuthSettings.MaxReturnPathLength - 1);

        using var atLimit = await host.CompleteAsync(await host.StartSignInAsync($"?return={limit}"));
        using var overLimit = await host.CompleteAsync(await host.StartSignInAsync($"?return={limit}a"));

        Assert.AreEqual("https://frontend.example.org" + limit, atLimit.Headers.Location!.AbsoluteUri);
        Assert.AreEqual("https://frontend.example.org/beheer", overLimit.Headers.Location!.AbsoluteUri);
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
