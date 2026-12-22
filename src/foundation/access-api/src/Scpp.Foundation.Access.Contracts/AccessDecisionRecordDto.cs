using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

public sealed class AccessDecisionRecordDto
{
    public required AccessDecisionOutcome Outcome { get; init; }
    public required AccessRequestPersonDto By { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset At { get; init; }

    public required string Comment { get; init; }

    public required bool Notified { get; init; }

    /// <summary>The access policy approved it, not a manager. Left out when it did not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Automatic { get; init; }
}
