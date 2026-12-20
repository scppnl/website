using System.Globalization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>
/// How the API reaches Bold for reservation WebKeys: the organization, the front door devices, the device group with both,
/// the Bold user every share goes to and the API key. Required at startup when WebKeys are enabled. A class, not a record,
/// so that a stray log of it cannot print the key.
/// </summary>
internal sealed class BoldWebKeySettings(
    long organizationId, long largeFrontDoor, long smallFrontDoor, long bothFrontDoors, long receiver, BoldCredentials credentials)
{
    private const string ConfigurationError =
        "Configure Booking:WebKeys:OrganizationId, LargeFrontDoor, SmallFrontDoor, BothFrontDoors and Receiver as positive whole numbers, " +
        "and BOOKING_BOLD_API_KEY_JSON (key_id, secret).";

    internal long OrganizationId { get; } = organizationId;

    /// <summary>The Bold device of the large building's front door.</summary>
    internal long LargeFrontDoor { get; } = largeFrontDoor;

    /// <summary>The Bold device of the small building's front door.</summary>
    internal long SmallFrontDoor { get; } = smallFrontDoor;

    /// <summary>The Bold device group with both front doors.</summary>
    internal long BothFrontDoors { get; } = bothFrontDoors;

    /// <summary>The Bold user that receives every share. Renters have no Bold account: they get the link only.</summary>
    internal long Receiver { get; } = receiver;

    internal BoldCredentials Credentials { get; } = credentials;

    internal static BoldWebKeySettings Load(IConfiguration configuration)
    {
        // Never includes the secret JSON or a parsing exception in startup logs.
        var credentials = BoldCredentials.Load(configuration["BOOKING_BOLD_API_KEY_JSON"], ConfigurationError);
        var organizationId = Positive(configuration["Booking:WebKeys:OrganizationId"]);
        var large = Positive(configuration["Booking:WebKeys:LargeFrontDoor"]);
        var small = Positive(configuration["Booking:WebKeys:SmallFrontDoor"]);
        var both = Positive(configuration["Booking:WebKeys:BothFrontDoors"]);
        var receiver = Positive(configuration["Booking:WebKeys:Receiver"]);
        return organizationId is null || large is null || small is null || both is null || receiver is null
            ? throw new InvalidOperationException(ConfigurationError)
            : new(organizationId.Value, large.Value, small.Value, both.Value, receiver.Value, credentials);
    }

    private static long? Positive(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : null;
}
