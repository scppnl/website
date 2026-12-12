using Microsoft.AspNetCore.Authorization;

namespace Scpp.Shared.Api.Authentication;

/// <summary>The claims of an access token of the auth API, and the rule that every caller names themselves.</summary>
public static class BearerPolicies
{
    /// <summary>The claim of the access token that lists the user's permissions, one claim per permission.</summary>
    public const string PermissionsClaim = "permissions";

    /// <summary>The claim with the user's e-mail address, which is also the identity's name.</summary>
    public const string EmailClaim = "email";

    /// <summary>True when the token names an e-mail address. An empty claim does not count.</summary>
    public static bool HasEmail(AuthorizationHandlerContext context) =>
        context.User.FindFirst(EmailClaim) is { Value.Length: > 0 };
}
