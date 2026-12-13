namespace Scpp.Foundation.Access.Api.Authentication;

/// <summary>The names of the access rules of the access API, and the settings that configure them.</summary>
internal static class AccessPolicies
{
    /// <summary>Signed-in users holding the configured manage permission.</summary>
    internal const string Manage = "manage-access-requests";

    /// <summary>The configuration section of the issuer and the audience of the tokens the API accepts.</summary>
    internal const string AuthSection = "Access:Auth";

    /// <summary>The configuration key of the permission that lets a user manage requests.</summary>
    internal const string PermissionSetting = "Access:ManagePermission";

    /// <summary>The permission when the setting is absent.</summary>
    internal const string DefaultPermission = "access-requests.manage";
}
