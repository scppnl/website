using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Decisions;

internal sealed record LockAccessTarget(AccessRequestRecord Request, AccessLockId Lock, string WireName, long UserId, long DeviceId, CancellationToken Budget);
