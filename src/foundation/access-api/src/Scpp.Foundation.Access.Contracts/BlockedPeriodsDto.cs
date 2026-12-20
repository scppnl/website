namespace Scpp.Foundation.Access.Contracts;

public sealed class BlockedPeriodsDto
{
    public required IReadOnlyList<BlockedPeriodDto> Periods { get; init; }
}
