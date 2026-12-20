using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>
/// Only a name: no e-mail address, phone number, invitation, super user or device maintenance, so Bold has nobody to invite and
/// nothing to notify, and the user can do nothing but receive a share.
/// </summary>
internal sealed class BoldCreateUserRequest
{
    public required long OrganizationId { get; init; }
    public required string FirstName { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LastName { get; init; }

    /// <summary>The key reference: finds the user again, and makes a repeated attempt find it instead of making a second one.</summary>
    public required string ExternalId { get; init; }

    public required string Remarks { get; init; }

    /// <summary>
    /// Bold deletes the user this long after it was made, so users of past reservations do not pile up in the portal. It has to
    /// outlast the rental, which can be booked well ahead: see <see cref="BoldAutoRemoveAfterExtensions.CoveringRentalEnd"/>.
    /// </summary>
    public required BoldAutoRemoveAfter AutoRemoveAfter { get; init; }
}
