namespace Scpp.Foundation.Access.Api.UnitTests.Policies;

internal sealed record PolicyCaseExpectation
{
    public required string Outcome { get; init; }

    public required string[] Reasons { get; init; }
}
