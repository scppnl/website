using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>The latest decision on a stored request. A request that is pending has none.</summary>
internal sealed record AccessRequestDecisionRecord
{
    public required AccessDecisionOutcome Outcome { get; init; }

    /// <summary>The manager, from their sign-in session.</summary>
    public required AccessRequestPerson By { get; init; }

    public required DateTimeOffset At { get; init; }

    /// <summary>The explanation for the requester; empty when there is none.</summary>
    public required string Comment { get; init; }

    /// <summary>Whether the requester was e-mailed the decision. Nothing is sent yet, so this is false.</summary>
    public required bool Notified { get; init; }
}
