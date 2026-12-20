namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>So that a slow Bold ends in an answer of this API and not in Cloud Run giving up on the request (30 seconds). Each call to Bold also has its own, longer timeout.</summary>
internal sealed record BoldBudgets(TimeSpan Lookup, TimeSpan Sync)
{
    internal static BoldBudgets Default { get; } = new(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(12));
}
