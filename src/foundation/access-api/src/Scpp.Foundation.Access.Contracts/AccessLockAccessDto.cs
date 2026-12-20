namespace Scpp.Foundation.Access.Contracts;

public sealed class AccessLockAccessDto
{
    public required IReadOnlyList<AccessLockShareDto> Locks { get; init; }
}
