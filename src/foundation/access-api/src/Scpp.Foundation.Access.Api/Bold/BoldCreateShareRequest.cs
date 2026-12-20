namespace Scpp.Foundation.Access.Api.Bold;

internal sealed class BoldCreateShareRequest
{
    public required long OrganizationId { get; init; }
    public required BoldShareSourceRequest Source { get; init; }
    public required BoldShareReceiverRequest Receiver { get; init; }
    public required string StartDate { get; init; }
    public required string StartTime { get; init; }
    public required string EndDate { get; init; }
    public required string EndTime { get; init; }
    public BoldSharePermissions Permissions { get; init; } = new();

    /// <summary>Required by Bold: a share made without it is refused as invalid input (<c>400</c>).</summary>
    public BoldPersonalSettings PersonalSettings { get; init; } = new();

    /// <summary>Recognizes the share as the API's own, and makes a repeated attempt a duplicate instead of a second share.</summary>
    public required string ExternalId { get; init; }

    public bool SendNotifications { get; init; } = true;

    /// <summary>Bold deletes the share this long after it has ended, so ended shares do not pile up in the portal.</summary>
    public BoldAutoRemoveAfter AutoRemoveAfter { get; init; } = BoldAutoRemoveAfter.Week;
}
