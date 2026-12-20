namespace Scpp.Foundation.Access.Contracts;

public sealed class AccessRequestDecisionDto
{
    public required AccessDecisionOutcome Outcome { get; init; }

    public string Comment { get; init; } = "";

    public bool Notify { get; init; }
}
