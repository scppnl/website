using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

internal sealed record AccessRequestDecisionRecord
{
    public required AccessDecisionOutcome Outcome { get; init; }

    public required AccessRequestPerson By { get; init; }

    public required DateTimeOffset At { get; init; }

    public required string Comment { get; init; }

    public required bool Notified { get; init; }

    /// <summary>The access policy approved it, not a manager.</summary>
    public bool Automatic { get; init; }
}
