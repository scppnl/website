namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>
/// How long the Bold part of a request may take altogether, so that a slow Bold ends in an answer of this API and not in Cloud Run
/// giving up on the request (30 seconds). Each call to Bold also has its own, longer timeout.
/// </summary>
/// <param name="Lookup">Finding the user of a requester, all pages together.</param>
/// <param name="Sync">Bringing the shares of every lock in line, all locks together (they are handled at the same time).</param>
internal sealed record BoldBudgets(TimeSpan Lookup, TimeSpan Sync)
{
    internal static BoldBudgets Default { get; } = new(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(12));
}
