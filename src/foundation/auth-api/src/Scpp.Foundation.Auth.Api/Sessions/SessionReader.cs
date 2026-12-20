using System.Text.Json;
using Scpp.Foundation.Auth.Api.Access;
using Scpp.Foundation.Auth.Api.Endpoints;
using Scpp.Foundation.Auth.Api.Serialization;

namespace Scpp.Foundation.Auth.Api.Sessions;

internal sealed class SessionReader(CookieProtector protector, AccessPolicy policy, TimeProvider clock)
{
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
