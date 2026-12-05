using System.Text.Json;
using Scpp.Foundation.Auth.Api.Access;
using Scpp.Foundation.Auth.Api.Endpoints;
using Scpp.Foundation.Auth.Api.Serialization;

namespace Scpp.Foundation.Auth.Api.Sessions;

/// <summary>
/// Reads the session cookie of a request and applies the rules that decide whether it still counts: it must decrypt,
/// be of the current version, not be expired, and belong to an account that is still allowed.
/// </summary>
internal sealed class SessionReader(CookieProtector protector, AccessPolicy policy, TimeProvider clock)
{
    /// <summary>The session of the request, or <c>null</c> when there is none that is valid now.</summary>
    internal SessionPayload? ReadValid(HttpRequest request)
    {
        var session = Read(request);
        return session is null || clock.GetUtcNow().ToUnixTimeSeconds() >= session.ExpiresAt ||
            session.Version != GoogleCallbackEndpoint.SessionVersion ||
            policy.Evaluate(session.HostedDomain, session.Email) != AccessDecision.Allowed
            ? null
            : session;
    }

    private SessionPayload? Read(HttpRequest request)
    {
        var plaintext = protector.Unprotect(AuthCookies.Session, request.Cookies[AuthCookies.Session]);
        if (plaintext.IsEmpty) {
            return null;
        }

        try {
            return JsonSerializer.Deserialize(plaintext.Span, AuthJsonContext.Default.SessionPayload);
        } catch (JsonException) {
            return null;
        }
    }
}
