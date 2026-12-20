using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

public sealed class AccessRequestHistoryEntryDto
{
    public required AccessHistoryEvent Event { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset At { get; init; }

    public bool Revised { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessRequestPersonDto? By { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Notified { get; init; }
}
