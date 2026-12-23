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

    /// <summary>The access policy approved it, not a manager. Left out when it did not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Automatic { get; init; }
}
