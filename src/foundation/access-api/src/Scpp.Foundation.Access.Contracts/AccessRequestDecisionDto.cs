namespace Scpp.Foundation.Access.Contracts;

/// <summary>The body of <c>PUT /access/requests/{id}/decision</c>: the decision on one request.</summary>
public sealed class AccessRequestDecisionDto
{
    public required AccessDecisionOutcome Outcome { get; init; }

    /// <summary>The explanation for the requester. Empty when none is given.</summary>
    public string Comment { get; init; } = "";

    /// <summary>Whether the requester is e-mailed the decision.</summary>
    public bool Notify { get; init; }
}
