using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>Days count from Monday (0); times and durations are minutes, in Europe/Amsterdam.</summary>
internal sealed record AccessPolicyRules
{
    public required AccessPolicyMode Mode { get; init; }

    public required IReadOnlyList<string> Groups { get; init; }

    public int? MonthlyLimit { get; init; }

    public required IReadOnlyList<int> Days { get; init; }

    public required int Start { get; init; }

    public required int End { get; init; }

    public required int MaximumDuration { get; init; }

    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    public required bool AllowOvernight { get; init; }
}
