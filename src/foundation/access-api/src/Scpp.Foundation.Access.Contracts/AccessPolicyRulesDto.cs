namespace Scpp.Foundation.Access.Contracts;

/// <summary>
/// The rules of one category as a manager saves them. Every field must be sent, so a forgotten one never turns into a rule.
/// Days count from Monday (0) to Sunday (6); times and durations are minutes, in Europe/Amsterdam.
/// </summary>
public sealed class AccessPolicyRulesDto
{
    public required AccessPolicyMode Mode { get; init; }

    public required IReadOnlyList<string> Groups { get; init; }

    public required int? MonthlyLimit { get; init; }

    public required IReadOnlyList<int> Days { get; init; }

    public required int Start { get; init; }

    public required int End { get; init; }

    public required int MaximumDuration { get; init; }

    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    public required bool AllowOvernight { get; init; }
}
