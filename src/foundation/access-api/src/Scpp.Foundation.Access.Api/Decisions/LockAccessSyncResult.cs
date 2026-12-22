using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Decisions;

internal sealed record LockAccessSyncResult(LockAccessSyncOutcome Outcome, StoredAccessRequest? Request)
{
    /// <summary>
    /// The sync brings Bold in line with whatever is stored then, so its result can describe another decision than
    /// <paramref name="saved"/> holds, which is then neither mailed nor reported. Every decision adds a history entry.
    /// </summary>
    internal bool Supersedes(StoredAccessRequest saved) =>
        Request is { } latest && latest.Request.History.Count != saved.Request.History.Count;
}
