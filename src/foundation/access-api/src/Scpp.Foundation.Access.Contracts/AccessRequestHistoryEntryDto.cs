using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>One step in the life of an access request.</summary>
public sealed class AccessRequestHistoryEntryDto
{
    public required AccessHistoryEvent Event { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset At { get; init; }

    /// <summary>True when an earlier decision was changed.</summary>
    public bool Revised { get; init; }

    /// <summary>The manager, for decisions.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessRequestPersonDto? By { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Notified { get; init; }
}
