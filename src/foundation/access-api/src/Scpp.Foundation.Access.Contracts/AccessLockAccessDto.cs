namespace Scpp.Foundation.Access.Contracts;

/// <summary>What the API has set up in the smart-lock system for a request, one entry per lock.</summary>
public sealed class AccessLockAccessDto
{
    public required IReadOnlyList<AccessLockShareDto> Locks { get; init; }
}
