using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>An access request, as returned to the member who made it and to managers.</summary>
public sealed class AccessRequestDto
{
    /// <summary>Opaque identifier of the request.</summary>
    public required string Id { get; init; }

    /// <summary>Who asked, from the sign-in session.</summary>
    public required AccessRequestPersonDto Requester { get; init; }

    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }

    public required string Reason { get; init; }
    public required AccessRequestStatus Status { get; init; }

    /// <summary>Set by the API when the request is received.</summary>
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset SubmittedAt { get; init; }

    /// <summary>The latest decision; missing while the request is pending.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessDecisionRecordDto? Decision { get; init; }

    public required IReadOnlyList<AccessRequestHistoryEntryDto> History { get; init; }
}
