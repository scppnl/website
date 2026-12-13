namespace Scpp.Foundation.Access.Contracts;

/// <summary>The answer of <c>GET /access/blocked-periods</c>.</summary>
public sealed class BlockedPeriodsDto
{
    /// <summary>The blocked periods that overlap the range asked for, the ones that start first first. They never overlap or touch each other.</summary>
    public required IReadOnlyList<BlockedPeriodDto> Periods { get; init; }
}
