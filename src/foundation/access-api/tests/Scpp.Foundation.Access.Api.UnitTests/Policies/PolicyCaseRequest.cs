namespace Scpp.Foundation.Access.Api.UnitTests.Policies;

/// <summary>The request of the policy page's simulator: a weekday, clock times and how many days later it ends.</summary>
internal sealed record PolicyCaseRequest
{
    public required string Group { get; init; }

    public required int ApprovedThisMonth { get; init; }

    public required int StartDay { get; init; }

    public required int Start { get; init; }

    public required int End { get; init; }

    public required int DepartureOffset { get; init; }

    public required string[] Locks { get; init; }
}
