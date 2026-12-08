using Scpp.Foundation.Access.Api.Bold;

namespace Scpp.Foundation.Access.Api.Decisions;

/// <summary>What Bold lists for one user on one door, sorted by whether this API can recognize the share as its own.</summary>
internal sealed class ListedShares
{
    /// <summary>The shares whose external id names this request and lock.</summary>
    internal required IReadOnlyList<BoldShare> Own { get; init; }

    /// <summary>The ids of every share listed, whether or not its external id is shown: a share recorded for the lock is found by its id.</summary>
    internal required IReadOnlySet<long> Ids { get; init; }

    /// <summary>At least one share has no external id, so it cannot be told apart from one this API made.</summary>
    internal required bool HasUnidentifiable { get; init; }
}
