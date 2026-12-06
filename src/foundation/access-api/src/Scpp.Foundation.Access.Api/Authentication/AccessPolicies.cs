using Microsoft.AspNetCore.Authorization;

namespace Scpp.Foundation.Access.Api.Authentication;

internal static class AccessPolicies
{
    /// <summary>Signed-in users holding the configured manage permission.</summary>
    internal const string Manage = "manage-access-requests";

    /// <summary>The claim of the access token that lists the user's permissions, one claim per permission.</summary>
    internal const string PermissionsClaim = "permissions";

    /// <summary>The claim with the user's e-mail address, which is also the identity's name.</summary>
    internal const string EmailClaim = "email";

    /// <summary>True when the token names an e-mail address. An empty claim does not count.</summary>
    internal static bool HasEmail(AuthorizationHandlerContext context) =>
        context.User.FindFirst(EmailClaim) is { Value.Length: > 0 };
}
