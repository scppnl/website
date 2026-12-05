using System.Net;
using Microsoft.IdentityModel.Tokens;
using Scpp.Foundation.Auth.Api.Sessions;
using Scpp.Foundation.Auth.Api.UnitTests.Testing;
using Serilog.Events;

namespace Scpp.Foundation.Auth.Api.UnitTests.Endpoints;

[TestClass]
public sealed class GoogleCallbackTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);

    public static IEnumerable<object[]> InvalidTokens =>
    [
        [new IdTokenClaims { Nonce = "another-nonce" }],
        [new IdTokenClaims { ExpiresAt = Now.AddMinutes(-5), IssuedAt = Now.AddHours(-1) }],
        [new IdTokenClaims { IssuedAt = Now.AddMinutes(5), ExpiresAt = Now.AddHours(1) }],
        [new IdTokenClaims { OmitIssuedAt = true }],
        [new IdTokenClaims { SigningKey = TestSigningKey.Forged }],
        [new IdTokenClaims { SigningKey = TestSigningKey.Unpublished }],
        [new IdTokenClaims { Issuer = "https://evil.example" }],
        [new IdTokenClaims { Audience = "another-client.apps.googleusercontent.com" }],
        [new IdTokenClaims { AuthorizedParty = "another-client.apps.googleusercontent.com" }],
        [new IdTokenClaims { Algorithm = SecurityAlgorithms.RsaSha384 }],
    ];

    [TestMethod]
    [DynamicData(nameof(InvalidTokens))]
    public async Task InvalidIdTokenGoesBackToTheSignInPageWithoutASession(IdTokenClaims claims)
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SignInAsync(claims);

        Assert.AreEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.AreEqual("https://frontend.example.org/inloggen", response.Headers.Location!.AbsoluteUri);
        Assert.IsNull(ResponseCookies.Value(response, AuthCookies.Session));
    }

    [TestMethod]
    public async Task TokenThatExpiredWithinTheClockSkewIsStillAccepted()
    {
        await using var host = await AuthTestHost.StartAsync();

        using var response = await host.SignInAsync(new IdTokenClaims { ExpiresAt = Now.AddSeconds(-30), IssuedAt = Now.AddHours(-1) });

        Assert.AreEqual("https://frontend.example.org/beheer", response.Headers.Location!.AbsoluteUri);
    }

    [TestMethod]
    public async Task UnsignedTokenIsRejected()
    {
        await using var host = await AuthTestHost.StartAsync();
        var attempt = await host.StartSignInAsync();
        host.Google.IdToken = "eyJhbGciOiJub25lIn0.eyJzdWIiOiIxIiwiZW1haWwiOiJhQHNjcHAubmwifQ.";

        using var response = await host.GetAsync(
            $"/auth/google/callback?code={AuthTestHost.AuthorizationCode}&state={attempt.State}", attempt.FlowCookie);

        Assert.AreEqual("https://frontend.example.org/inloggen", response.Headers.Location!.AbsoluteUri);
    }

    [TestMethod]
    public async Task NonJwtTokenIsRejected()
    {
        await using var host = await AuthTestHost.StartAsync();
        var attempt = await host.StartSignInAsync();
        host.Google.IdToken = "not-a-jwt";

        using var response = await host.GetAsync(
            $"/auth/google/callback?code={AuthTestHost.AuthorizationCode}&state={attempt.State}", attempt.FlowCookie);

        Assert.AreEqual("https://frontend.example.org/inloggen", response.Headers.Location!.AbsoluteUri);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.Unauthorized, "{\"error\":\"invalid_client\",\"error_description\":\"Unauthorized\"}", "InvalidClient")]
    [DataRow(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\",\"error_description\":\"Bad Request\"}", "InvalidGrant")]
    [DataRow(HttpStatusCode.BadRequest, "{\"error\":\"redirect_uri_mismatch\"}", "RedirectUriMismatch")]
    [DataRow(HttpStatusCode.BadRequest, "{\"error\":\"unauthorized_client\"}", "UnauthorizedClient")]
    [DataRow(HttpStatusCode.BadRequest, "{\"error\":\"invalid_request\"}", "InvalidRequest")]
    [DataRow(HttpStatusCode.BadRequest, "{\"error\":\"something_new\"}", "Other")]
    [DataRow(HttpStatusCode.BadRequest, "{}", "Other")]
    [DataRow(HttpStatusCode.BadRequest, "not json", "Other")]
    [DataRow(HttpStatusCode.BadRequest, "", "Other")]
    public async Task RejectedCodeExchangeLogsGooglesReasonAndGoesBackToTheSignInPage(HttpStatusCode status, string body, string expected)
    {
        await using var host = await AuthTestHost.StartAsync();
        host.Google.TokenStatus = status;
        host.Google.TokenBody = body;

        using var response = await host.SignInAsync();

        Assert.AreEqual("https://frontend.example.org/inloggen", response.Headers.Location!.AbsoluteUri);
        Assert.IsNull(ResponseCookies.Value(response, AuthCookies.Session));
        var rejection = host.Sink.Events.Single(logEvent =>
            logEvent.MessageTemplate.Text == "Google token exchange rejected with {TokenRejection} ({StatusCode})");
        Assert.AreEqual(LogEventLevel.Warning, rejection.Level);
        Assert.AreEqual(expected, ((ScalarValue)rejection.Properties["TokenRejection"]).Value!.ToString());
        Assert.AreEqual((int)status, ((ScalarValue)rejection.Properties["StatusCode"]).Value);
        Assert.IsTrue(host.Sink.Events.Any(logEvent =>
            logEvent.MessageTemplate.Text == "Google sign-in finished with {Outcome}" &&
            ((ScalarValue)logEvent.Properties["Outcome"]).Value!.ToString() == "CodeRejected"));
    }

    [TestMethod]
    public async Task ClientSecretWithALineBreakIsSentToGoogleWithoutIt()
    {
        await using var host = await AuthTestHost.StartAsync(builder =>
            builder.Configuration["AUTH_GOOGLE_CLIENT_SECRET"] = "\uFEFF" + AuthTestHost.ClientSecret + "\r\n");

        using var response = await host.SignInAsync();

        Assert.AreEqual("https://frontend.example.org/beheer", response.Headers.Location!.AbsoluteUri);
        Assert.IsTrue(host.Google.TokenRequests.TryPeek(out var request));
        Assert.AreEqual(AuthTestHost.ClientSecret, request["client_secret"]);
    }
}
