using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>One step in the life of a stored request.</summary>
internal sealed class AccessRequestHistoryRecord
{
    public required AccessHistoryEvent Event { get; init; }
    public required DateTimeOffset At { get; init; }

    /// <summary>True when an earlier decision was changed.</summary>
    public bool Revised { get; init; }
}
