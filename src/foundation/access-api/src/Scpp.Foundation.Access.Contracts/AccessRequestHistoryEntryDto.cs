namespace Scpp.Foundation.Access.Contracts;

/// <summary>One step in the life of an access request.</summary>
public sealed class AccessRequestHistoryEntryDto
{
    public required AccessHistoryEvent Event { get; init; }
    public required DateTimeOffset At { get; init; }

    /// <summary>True when an earlier decision was changed.</summary>
    public bool Revised { get; init; }

    /// <summary>The e-mail address of the manager, for decisions.</summary>
    public string? By { get; init; }

    public bool? Notified { get; init; }
}
