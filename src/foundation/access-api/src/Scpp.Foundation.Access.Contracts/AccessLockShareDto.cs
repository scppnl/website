namespace Scpp.Foundation.Access.Contracts;

/// <summary>The state of the smart-lock access for one lock of a request.</summary>
public sealed class AccessLockShareDto
{
    public required AccessLockId Lock { get; init; }
    public required AccessLockShareState State { get; init; }
}
