using Scpp.Foundation.Access.Api.Bold;

namespace Scpp.Foundation.Access.Api.Decisions;

internal sealed class ListedShares
{
    internal required IReadOnlyList<BoldShare> Own { get; init; }

    /// <summary>The ids of every share listed, whether or not its external id is shown: a share recorded for the lock is found by its id.</summary>
    internal required IReadOnlySet<long> Ids { get; init; }

    /// <summary>At least one share has no external id, so it cannot be told apart from one this API made.</summary>
    internal required bool HasUnidentifiable { get; init; }
}
