namespace Scpp.Foundation.Access.Api.Authentication;

internal static class AccessPolicies
{
    /// <summary>Signed-in users holding the configured manage permission.</summary>
    internal const string Manage = "manage-access-requests";

    /// <summary>The claim of the access token that lists the user's permissions, one claim per permission.</summary>
    internal const string PermissionsClaim = "permissions";

    /// <summary>The claim with the user's e-mail address, which is also the identity's name.</summary>
    internal const string EmailClaim = "email";
}
