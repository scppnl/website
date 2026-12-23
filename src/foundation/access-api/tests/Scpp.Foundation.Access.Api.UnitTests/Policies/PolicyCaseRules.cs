namespace Scpp.Foundation.Access.Api.UnitTests.Policies;

internal sealed record PolicyCaseRules
{
    public required string Mode { get; init; }

    public required string[] Groups { get; init; }

    public required int? MonthlyLimit { get; init; }

    public required int[] Days { get; init; }

    public required int Start { get; init; }

    public required int End { get; init; }

    public required int MaximumDuration { get; init; }

    public required string[] Locks { get; init; }

    public required bool AllowOvernight { get; init; }
}
