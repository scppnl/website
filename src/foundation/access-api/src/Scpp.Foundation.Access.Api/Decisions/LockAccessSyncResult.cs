using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Decisions;

internal sealed record LockAccessSyncResult(LockAccessSyncOutcome Outcome, StoredAccessRequest? Request)
{
    /// <summary>Being in line is not the same: once the period has ended, the shares are removed instead of made.</summary>
    internal bool GrantsEveryLock =>
        Request?.Request is { LockAccess: { } access } request &&
        request.Locks.All(id => access.Locks.Any(share => share.Lock == id && share.State == AccessLockShareState.Granted));

    /// <summary>
    /// The sync brings Bold in line with whatever is stored then, so its result can describe another decision than
    /// <paramref name="saved"/> holds, which is then neither mailed nor reported. Every decision adds a history entry.
    /// </summary>
    internal bool Supersedes(StoredAccessRequest saved) =>
        Request is { } latest && latest.Request.History.Count != saved.Request.History.Count;
}
