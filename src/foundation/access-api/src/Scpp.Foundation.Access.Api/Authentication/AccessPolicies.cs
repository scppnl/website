namespace Scpp.Foundation.Access.Api.Authentication;

internal static class AccessPolicies
{
    /// <summary>Signed-in users holding the configured manage permission.</summary>
    internal const string Manage = "manage-access-requests";

    /// <summary>The claim of the access token that lists the user's permissions, one claim per permission.</summary>
    internal const string PermissionsClaim = "permissions";
}
