namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>A member waits for the group lookup when submitting. When it takes longer, the board decides.</summary>
internal sealed record PolicyBudgets(TimeSpan Groups)
{
    internal static PolicyBudgets Default { get; } = new(TimeSpan.FromSeconds(5));
}
