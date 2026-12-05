namespace Scpp.Foundation.Access.Contracts;

/// <summary>The body of <c>POST /access-requests</c>: what a member asks for.</summary>
public sealed class SubmitAccessRequestDto
{
    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    /// <summary>Local Europe/Amsterdam time as <c>YYYY-MM-DDTHH:mm</c>, without an offset.</summary>
    public required string Start { get; init; }

    /// <summary>Local Europe/Amsterdam time as <c>YYYY-MM-DDTHH:mm</c>, without an offset.</summary>
    public required string End { get; init; }

    public required string Reason { get; init; }
}
