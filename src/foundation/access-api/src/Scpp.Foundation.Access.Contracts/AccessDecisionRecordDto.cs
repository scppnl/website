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
}
