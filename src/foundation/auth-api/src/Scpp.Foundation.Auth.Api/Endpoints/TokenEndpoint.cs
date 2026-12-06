using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Auth.Api.Access;
using Scpp.Foundation.Auth.Api.Configuration;
using Scpp.Foundation.Auth.Api.Google;
using Scpp.Foundation.Auth.Api.Serialization;
using Scpp.Foundation.Auth.Api.Sessions;
using Scpp.Foundation.Auth.Api.Tokens;
using Scpp.Foundation.Auth.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Auth.Api.Endpoints;

/// <summary>
/// Exchanges the session cookie for a short-lived bearer token. The APIs behind the gateway never see the host-only
/// session cookie, so this is how the signed-in user proves who they are to them. Only the foundation site's origin may
/// ask, the token never outlives the session, and permissions are looked up again, failing closed.
/// </summary>
internal sealed class TokenEndpoint(
    AuthSettings settings,
    SessionReader sessions,
    PermissionResolver permissions,
    AccessTokenIssuer issuer,
    TimeProvider clock,
    ILogger<TokenEndpoint> logger)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    internal async Task<Results<ApiResult<TokenResponseDto>, ApiErrorResult>> PostAsync(
        HttpContext context, CancellationToken cancellationToken)
    {
        var origin = context.Request.Headers.Origin.ToString();
        if (!string.Equals(origin, settings.FrontendOrigin.GetLeftPart(UriPartial.Authority), StringComparison.Ordinal)) {
            return ApiResults.Forbidden("This request is not allowed from this origin.");
        }

        var session = sessions.ReadValid(context.Request);
        if (session is null) {
            return ApiResults.Unauthorized();
        }

        try {
            var granted = await permissions.ResolveAsync(session.Email, cancellationToken);
            return ApiResults.Ok(Issue(session, granted), AuthJsonContext.Default.ApiResponseTokenResponseDto);
        } catch (GoogleUnavailableException exception) {
            // Fail closed: a token with permissions we could not confirm would outlive the lookup.
            logger.LogWarning(exception,
                "Access token permissions lookup failed with {FailureCategory} in {GoogleOperation} with status {GoogleStatus} {GoogleErrorStatus}",
                exception.Category, exception.Operation, exception.StatusCode, exception.ErrorStatus);
            return ApiResults.Unavailable(SessionEndpoint.PermissionsUnavailableMessage);
        }
    }

    private TokenResponseDto Issue(SessionPayload session, IReadOnlyList<string> granted)
    {
        var now = clock.GetUtcNow();
        var expires = Min(now + Lifetime, DateTimeOffset.FromUnixTimeSeconds(session.ExpiresAt));
        logger.LogInformation("Access token issued with {PermissionCount} permissions", granted.Count);
        return new()
        {
            AccessToken = issuer.Issue(new(session, granted, now, expires)),
            ExpiresAt = expires,
        };
    }

    private static DateTimeOffset Min(DateTimeOffset first, DateTimeOffset second) => first <= second ? first : second;
}
