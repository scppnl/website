using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>
/// The body of <c>POST /access/requests</c>: what a member asks for. Who asks is never part of it: the API takes the
/// requester from the signed-in session.
/// </summary>
public sealed class SubmitAccessRequestDto
{
    /// <summary>The category is required by request validation.</summary>
    public AccessRequestCategory? Category { get; init; }

    /// <summary>The ids of the locks, without duplicates.</summary>
    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    /// <summary>When access starts, as a timestamp with an offset, such as <c>2026-12-28T16:00:00Z</c>.</summary>
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    /// <summary>When access ends, as a timestamp with an offset. After <see cref="Start"/>.</summary>
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }

    /// <summary>What the member needs access for, 10 to 500 characters.</summary>
    public required string Reason { get; init; }
}
