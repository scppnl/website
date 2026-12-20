namespace Scpp.Foundation.Access.Contracts;

public sealed class AccessLockShareDto
{
    public required AccessLockId Lock { get; init; }
    public required AccessLockShareState State { get; init; }
}
