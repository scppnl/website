namespace Scpp.Foundation.Booking.Api.Authentication;

/// <summary>The names of the access rules of the booking API, and the settings that configure them.</summary>
internal static class BookingPolicies
{
    /// <summary>Signed-in users holding the configured manage permission: the management routes.</summary>
    internal const string Manage = "manage-bookings";

    /// <summary>The configuration section of the issuer and the audience of the tokens the API accepts.</summary>
    internal const string AuthSection = "Booking:Auth";

    /// <summary>The configuration key of the permission that lets a user manage bookings.</summary>
    internal const string PermissionSetting = "Booking:ManagePermission";

    /// <summary>The permission when the setting is absent.</summary>
    internal const string DefaultPermission = "bookings.manage";
}
