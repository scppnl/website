namespace Scpp.Foundation.Access.Contracts;

/// <summary>An access request, as returned to the member who made it and to managers.</summary>
public sealed class AccessRequestDto
{
    /// <summary>Opaque identifier of the request.</summary>
    public required string Id { get; init; }

    /// <summary>Null when the e-mail address has no known name.</summary>
    public string? Name { get; init; }

    public required string Email { get; init; }
    public required IReadOnlyList<AccessLockId> Locks { get; init; }
    public required DateTimeOffset Start { get; init; }
    public required DateTimeOffset End { get; init; }
    public required DateTimeOffset SubmittedAt { get; init; }
    public required string Reason { get; init; }
    public required AccessRequestStatus Status { get; init; }
    public string? DecidedBy { get; init; }
    public DateTimeOffset? DecidedAt { get; init; }
    public string? Comment { get; init; }
    public bool? Notified { get; init; }
    public required IReadOnlyList<AccessRequestHistoryEntryDto> History { get; init; }
}
