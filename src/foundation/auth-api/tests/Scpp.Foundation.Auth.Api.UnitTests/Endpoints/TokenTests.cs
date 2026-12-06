using System.Net;
using System.Text.Json;
using Scpp.Foundation.Auth.Api.UnitTests.Testing;

namespace Scpp.Foundation.Auth.Api.UnitTests.Endpoints;

[TestClass]
public sealed class TokenTests
{
    [TestMethod]
    public async Task SignedInUserGetsATokenThatVerifiesAgainstTheJwks()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        var cookie = await PermissionHost.SignInAsync(host);

        using var response = await host.PostAsync("/auth/token", cookie, AuthTestHost.FrontendOrigin);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        Assert.AreEqual(AuthTestHost.FrontendOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        var token = await TestAccessTokens.ReadTokenAsync(response);
        var result = await TestAccessTokens.ValidateAsync(host, token, host.Clock.GetUtcNow().UtcDateTime);
        Assert.IsTrue(result.IsValid, result.Exception?.Message);
        Assert.IsTrue(TestAccessTokens.IsFixedWidthSignature(token));
        var claims = result.Claims;
        Assert.AreEqual("member@scpp.nl", claims["email"]);
        Assert.AreEqual("Jan Jansen", claims["name"]);
        Assert.AreEqual("1234567890", claims["sub"]);
        CollectionAssert.AreEqual(new[] { "bookings.manage", "contact.read" },
            ((IEnumerable<object>)claims["permissions"]).Cast<string>().ToArray());
    }

    [TestMethod]
    public async Task TokenIsSignedWithTheActiveKeyAndLivesFiveMinutes()
    {
        await using var host = await AuthTestHost.StartAsync();
        var cookie = await PermissionHost.SignInAsync(host);

        using var response = await host.PostAsync("/auth/token", cookie, AuthTestHost.FrontendOrigin);

        var body = await ApiBody.DataAsync(response);
        Assert.AreEqual(host.Clock.GetUtcNow().AddMinutes(5), body.GetProperty("expiresAt").GetDateTimeOffset());
        var token = body.GetProperty("accessToken").GetString()!;
        var header = JsonDocument.Parse(Microsoft.IdentityModel.Tokens.Base64UrlEncoder.DecodeBytes(token.Split('.')[0]));
        Assert.AreEqual("t2", header.RootElement.GetProperty("kid").GetString());
        Assert.AreEqual("ES256", header.RootElement.GetProperty("alg").GetString());
        Assert.AreEqual("at+jwt", header.RootElement.GetProperty("typ").GetString());
    }

    [TestMethod]
    public async Task UserWithoutPermissionsGetsAnEmptyPermissionsClaim()
    {
        await using var host = await AuthTestHost.StartAsync();
        var cookie = await PermissionHost.SignInAsync(host);

        using var response = await host.PostAsync("/auth/token", cookie, AuthTestHost.FrontendOrigin);

        var token = await TestAccessTokens.ReadTokenAsync(response);
        var result = await TestAccessTokens.ValidateAsync(host, token, host.Clock.GetUtcNow().UtcDateTime);
        Assert.IsTrue(result.IsValid, result.Exception?.Message);
        using var payload = JsonDocument.Parse(Microsoft.IdentityModel.Tokens.Base64UrlEncoder.DecodeBytes(token.Split('.')[1]));
        Assert.AreEqual(JsonValueKind.Array, payload.RootElement.GetProperty("permissions").ValueKind);
        Assert.AreEqual(0, payload.RootElement.GetProperty("permissions").GetArrayLength());
    }

    [TestMethod]
    public async Task TokenNeverOutlivesTheSession()
    {
        await using var host = await AuthTestHost.StartAsync();
        var cookie = await PermissionHost.SignInAsync(host);
        host.Clock.Advance(TimeSpan.FromHours(8) - TimeSpan.FromMinutes(2));

        using var response = await host.PostAsync("/auth/token", cookie, AuthTestHost.FrontendOrigin);

        var body = await ApiBody.DataAsync(response);
        Assert.AreEqual(DateTimeOffset.Parse("2026-11-21T20:00:00Z"), body.GetProperty("expiresAt").GetDateTimeOffset());
    }

    [TestMethod]
    public async Task TamperedTokenDoesNotVerify()
    {
        await using var host = await AuthTestHost.StartAsync();
        var cookie = await PermissionHost.SignInAsync(host);
        using var response = await host.PostAsync("/auth/token", cookie, AuthTestHost.FrontendOrigin);
        var token = await TestAccessTokens.ReadTokenAsync(response);

        var result = await TestAccessTokens.ValidateAsync(host, TestAccessTokens.TamperPayload(token), host.Clock.GetUtcNow().UtcDateTime);

        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task EveryTokenHasItsOwnId()
    {
        await using var host = await AuthTestHost.StartAsync();
        var cookie = await PermissionHost.SignInAsync(host);

        var first = await TestAccessTokens.ReadTokenAsync(await host.PostAsync("/auth/token", cookie, AuthTestHost.FrontendOrigin));
        var second = await TestAccessTokens.ReadTokenAsync(await host.PostAsync("/auth/token", cookie, AuthTestHost.FrontendOrigin));

        Assert.AreNotEqual(first, second);
    }

    [TestMethod]
    public async Task NoCookieIsUnauthorized()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.PostAsync("/auth/token", origin: AuthTestHost.FrontendOrigin);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = await ApiBody.ErrorAsync(response);
        Assert.AreEqual("unauthorized", error.GetProperty("code").GetString());
    }

    [TestMethod]
    public async Task ExpiredSessionIsUnauthorized()
    {
        await using var host = await AuthTestHost.StartAsync();
        var cookie = await PermissionHost.SignInAsync(host);
        host.Clock.Advance(TimeSpan.FromHours(8));

        using var response = await host.PostAsync("/auth/token", cookie, AuthTestHost.FrontendOrigin);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task AccountThatIsNoLongerAllowedIsUnauthorized()
    {
        await using var open = await AuthTestHost.StartAsync();
        var cookie = await PermissionHost.SignInAsync(open);
        await using var restricted = await AuthTestHost.StartAsync(builder =>
            builder.Configuration["Auth:AllowedEmails:0"] = "someone.else@scpp.nl");

        using var response = await restricted.PostAsync("/auth/token", cookie, AuthTestHost.FrontendOrigin);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("https://evil.example")]
    [DataRow("https://" + AuthTestHost.ApiHost)]
    public async Task OtherOriginsAreForbiddenEvenWithASession(string? origin)
    {
        await using var host = await AuthTestHost.StartAsync();
        var cookie = await PermissionHost.SignInAsync(host);

        using var response = await host.PostAsync("/auth/token", cookie, origin);

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain("accessToken", await response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task FailedGroupLookupIsUnavailableAndIssuesNothing()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        var cookie = await PermissionHost.SignInAsync(host);
        host.Clock.Advance(TimeSpan.FromMinutes(11));
        host.Google.GroupsStatus = HttpStatusCode.InternalServerError;

        using var response = await host.PostAsync("/auth/token", cookie, AuthTestHost.FrontendOrigin);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual("unavailable", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.DoesNotContain("accessToken", await response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task GetIsNotAllowed()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.GetAsync("/auth/token");

        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [TestMethod]
    public async Task FrontendOriginMayPreflightPost()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.PreflightAsync("/auth/token", AuthTestHost.FrontendOrigin, "POST");

        Assert.AreEqual(AuthTestHost.FrontendOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("POST", string.Join(',', response.Headers.GetValues("Access-Control-Allow-Methods")));
    }
}
