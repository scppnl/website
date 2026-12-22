using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

internal sealed record AccessRequestHistoryRecord
{
    public required AccessHistoryEvent Event { get; init; }
    public required DateTimeOffset At { get; init; }

    public bool Revised { get; init; }

    public AccessRequestPerson? By { get; init; }

    public bool? Notified { get; init; }

    /// <summary>The send attempt that owns this revision, including when Gmail's delivery result is unknown.</summary>
    public string? NotificationClaim { get; init; }

    /// <summary>The access policy approved it, not a manager.</summary>
    public bool Automatic { get; init; }
}
