namespace Scpp.Foundation.Access.Api.UnitTests.Policies;

/// <summary>A case of <c>policy-cases.json</c>, which the evaluator of the policy page reads too.</summary>
internal sealed record PolicyCase
{
    public required string Name { get; init; }

    public required string Category { get; init; }

    public required PolicyCaseRules Policy { get; init; }

    public required PolicyCaseRequest Request { get; init; }

    public required PolicyCaseExpectation Expected { get; init; }
}
