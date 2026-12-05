using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>The latest decision on a request. A request that is pending has none.</summary>
public sealed class AccessDecisionRecordDto
{
    public required AccessDecisionOutcome Outcome { get; init; }
    public required AccessRequestPersonDto By { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset At { get; init; }

    /// <summary>The explanation for the requester; empty when there is none.</summary>
    public required string Comment { get; init; }

    /// <summary>Whether the requester was e-mailed the decision.</summary>
    public required bool Notified { get; init; }
}
