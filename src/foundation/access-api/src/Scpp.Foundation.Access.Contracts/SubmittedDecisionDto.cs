using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>The decision as the member who submitted the request is told it.</summary>
public sealed class SubmittedDecisionDto
{
    public required AccessDecisionOutcome Outcome { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset At { get; init; }

    public required bool Notified { get; init; }

    /// <summary>The access policy approved it, not a manager. Left out when it did not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Automatic { get; init; }
}
