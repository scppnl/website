using Microsoft.AspNetCore.Authorization;

namespace Scpp.Shared.Api.Authentication;

public static class BearerPolicies
{
    public const string PermissionsClaim = "permissions";

    public const string EmailClaim = "email";

    public static bool HasEmail(AuthorizationHandlerContext context) =>
        context.User.FindFirst(EmailClaim) is { Value.Length: > 0 };
}
