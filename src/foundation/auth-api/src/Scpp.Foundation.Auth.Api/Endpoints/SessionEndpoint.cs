using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Auth.Api.Access;
using Scpp.Foundation.Auth.Api.Google;
using Scpp.Foundation.Auth.Api.Sessions;
using Scpp.Foundation.Auth.Api.Serialization;
using Scpp.Foundation.Auth.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Auth.Api.Endpoints;

/// <summary>
/// Reports the signed-in user, re-applying the domain rules and the group-based permissions so
/// configuration and membership changes take effect.
/// </summary>
internal sealed class SessionEndpoint(
    SessionReader sessions,
    PermissionResolver permissions,
    ILogger<SessionEndpoint> logger)
{
    internal const string PermissionsUnavailableMessage = "Permissions are temporarily unavailable. Please try again.";

    internal async Task<Results<ApiResult<SessionResponseDto>, ApiErrorResult>> GetAsync(
        HttpContext context, CancellationToken cancellationToken)
    {
        var session = sessions.ReadValid(context.Request);
        if (session is null) {
            return ApiResults.Unauthorized();
        }

        try {
            return ApiResults.Ok(new SessionResponseDto
            {
                Email = session.Email,
                Name = session.Name,
                ExpiresAt = DateTimeOffset.FromUnixTimeSeconds(session.ExpiresAt),
                Permissions = await permissions.ResolveAsync(session.Email, cancellationToken),
            }, AuthJsonContext.Default.ApiResponseSessionResponseDto);
        } catch (GoogleUnavailableException exception) {
            // Fail closed: without a trustworthy answer nobody is told which permissions they hold.
            logger.LogWarning(exception,
                "Session permissions lookup failed with {FailureCategory} in {GoogleOperation} with status {GoogleStatus} {GoogleErrorStatus}",
                exception.Category, exception.Operation, exception.StatusCode, exception.ErrorStatus);
            return ApiResults.Unavailable(PermissionsUnavailableMessage);
        }
    }
}
