using System.Text.Json;
using Scpp.Foundation.Auth.Api.Access;
using Scpp.Foundation.Auth.Api.Configuration;
using Scpp.Foundation.Auth.Api.Google;
using Scpp.Foundation.Auth.Api.Logging;
using Scpp.Foundation.Auth.Api.Serialization;
using Scpp.Foundation.Auth.Api.Sessions;

namespace Scpp.Foundation.Auth.Api.Endpoints;

/// <summary>
/// Finishes the flow: validates state, code and ID token, applies the domain rules, looks up the
/// user's group permissions and issues the session.
/// </summary>
internal sealed class GoogleCallbackEndpoint(
    AuthSettings settings,
    CookieProtector protector,
    GoogleOidcClient google,
    GoogleIdTokenValidator validator,
    AccessPolicy policy,
    PermissionResolver permissions,
    TimeProvider clock,
    ILogger<GoogleCallbackEndpoint> logger)
{
    internal const int SessionVersion = 2;
    internal static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);

    internal async Task<IResult> GetAsync(HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        var flow = ReadFlow(context.Request);
        var (outcome, identity) = await ResolveAsync(context.Request.Query, flow, cancellationToken);
        // Another site can send a visitor here (SameSite=Lax cookies travel on top-level navigations), so
        // cookies are only ended once the state proved that this attempt was started from this browser.
        var attemptIsOurs = outcome != SignInOutcome.InvalidState;
        if (attemptIsOurs) {
            AuthCookies.Clear(context.Response, AuthCookies.Flow);
        }

        if (outcome == SignInOutcome.Success) {
            logger.LogInformation("Google sign-in finished with {Outcome}", outcome);
            IssueSession(context.Response, identity!);
            // The flow cookie is encrypted, but the value is checked against the whitelist again before it is followed.
            var landing = AuthSettings.AllowedReturnPath(flow?.ReturnPath) ?? settings.PostSignInPath;
            return TypedResults.Redirect(settings.FrontendUri(landing).AbsoluteUri);
        }

        logger.LogWarning("Google sign-in finished with {Outcome}", outcome);
        if (attemptIsOurs) {
            AuthCookies.Clear(context.Response, AuthCookies.Session);
        }

        return outcome switch
        {
            SignInOutcome.ProviderUnavailable =>
                TypedResults.Text("Sign-in is temporarily unavailable. Please try again.", "text/plain", statusCode: StatusCodes.Status503ServiceUnavailable),
            SignInOutcome.WrongDomain or SignInOutcome.NotAuthorized or SignInOutcome.EmailUnverified =>
                TypedResults.Redirect(settings.FrontendUri(AuthSettings.AccessDeniedPath).AbsoluteUri),
            _ => TypedResults.Redirect(settings.FrontendUri(AuthSettings.SignInPath).AbsoluteUri),
        };
    }

    private async Task<(SignInOutcome Outcome, GoogleIdentity? Identity)> ResolveAsync(
        IQueryCollection query, FlowPayload? flow, CancellationToken cancellationToken)
    {
        if (CheckAttempt(query, flow) is { } failure) {
            return (failure, null);
        }

        try {
            var idToken = await google.ExchangeCodeAsync(query["code"].ToString(), flow!.CodeVerifier, cancellationToken);
            if (idToken is null) {
                return (SignInOutcome.CodeRejected, null);
            }

            var validation = await validator.ValidateAsync(idToken, flow.Nonce, cancellationToken);
            if (validation.Identity is null) {
                return (SignInOutcome.InvalidToken, null);
            }

            var outcome = Authorize(validation.Identity);
            if (outcome == SignInOutcome.Success) {
                // The session does not carry permissions. Looking them up here makes a Google problem refuse the
                // sign-in (fail closed) and gives the first session request fresh data.
                await permissions.RefreshAsync(validation.Identity.Email, cancellationToken);
            }

            return (outcome, validation.Identity);
        } catch (GoogleUnavailableException exception) {
            logger.LogWarning(exception,
                "Google sign-in provider failure {FailureCategory} in {GoogleOperation} with status {GoogleStatus} {GoogleErrorStatus}",
                exception.Category, exception.Operation, exception.StatusCode, exception.ErrorStatus);
            return (SignInOutcome.ProviderUnavailable, null);
        }
    }

    /// <summary>The state is checked first: nothing else in the query is trusted before it matches this browser's flow.</summary>
    private static SignInOutcome? CheckAttempt(IQueryCollection query, FlowPayload? flow)
    {
        var state = query["state"].ToString();
        if (flow is null || state.Length == 0 || !FixedTimeString.AreEqual(state, flow.State)) {
            return SignInOutcome.InvalidState;
        }

        if (query.ContainsKey("error")) {
            return SignInOutcome.Cancelled;
        }

        return query["code"].ToString().Length == 0 ? SignInOutcome.CodeRejected : null;
    }

    private SignInOutcome Authorize(GoogleIdentity identity)
    {
        if (!identity.EmailVerified) {
            return SignInOutcome.EmailUnverified;
        }

        return policy.Evaluate(identity.HostedDomain, identity.Email) switch
        {
            AccessDecision.Allowed => SignInOutcome.Success,
            AccessDecision.NotAuthorized => SignInOutcome.NotAuthorized,
            _ => SignInOutcome.WrongDomain,
        };
    }

    private FlowPayload? ReadFlow(HttpRequest request)
    {
        var plaintext = protector.Unprotect(AuthCookies.Flow, request.Cookies[AuthCookies.Flow]);
        if (plaintext.IsEmpty) {
            return null;
        }

        try {
            var flow = JsonSerializer.Deserialize(plaintext.Span, AuthJsonContext.Default.FlowPayload);
            var age = clock.GetUtcNow().ToUnixTimeSeconds() - flow?.CreatedAt;
            return age is >= 0 && age <= GoogleSignInEndpoint.FlowLifetime.TotalSeconds ? flow : null;
        } catch (JsonException) {
            return null;
        }
    }

    private void IssueSession(HttpResponse response, GoogleIdentity identity)
    {
        var now = clock.GetUtcNow();
        var expires = now.Add(SessionLifetime);
        var payload = new SessionPayload
        {
            Version = SessionVersion,
            Subject = identity.Subject,
            Email = identity.Email,
            HostedDomain = identity.HostedDomain,
            Name = identity.Name,
            IssuedAt = now.ToUnixTimeSeconds(),
            ExpiresAt = expires.ToUnixTimeSeconds(),
        };
        response.Cookies.Append(AuthCookies.Session,
            protector.Protect(AuthCookies.Session, JsonSerializer.SerializeToUtf8Bytes(payload, AuthJsonContext.Default.SessionPayload)),
            AuthCookies.Options(expires));
    }
}
