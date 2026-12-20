using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Decisions;

internal sealed record LockAccessSyncResult(LockAccessSyncOutcome Outcome, StoredAccessRequest? Request);
