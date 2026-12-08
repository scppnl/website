using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Decisions;

/// <param name="Outcome">Whether Bold is in line with the request.</param>
/// <param name="Request">The request as last known, with the access that was recorded; null when it no longer exists.</param>
internal sealed record LockAccessSyncResult(LockAccessSyncOutcome Outcome, StoredAccessRequest? Request);
