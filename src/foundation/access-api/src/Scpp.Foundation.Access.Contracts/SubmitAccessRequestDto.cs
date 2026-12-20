using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>Who asks is never part of it: the API takes the requester from the signed-in session.</summary>
public sealed class SubmitAccessRequestDto
{
    public AccessRequestCategory? Category { get; init; }

    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }

    public required string Reason { get; init; }
}
