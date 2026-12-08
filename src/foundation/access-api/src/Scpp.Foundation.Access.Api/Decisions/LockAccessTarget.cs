using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Decisions;

/// <summary>One lock of a request, with the Bold user and device its share is about.</summary>
/// <param name="Request">The request, as read.</param>
/// <param name="Lock">The lock.</param>
/// <param name="WireName">The lock's name in JSON, which is part of the external id of its share.</param>
/// <param name="UserId">The Bold user the share is for.</param>
/// <param name="DeviceId">The Bold device of the lock.</param>
/// <param name="Budget">Cancelled when the time for the Bold part of the request is used up.</param>
internal sealed record LockAccessTarget(AccessRequestRecord Request, AccessLockId Lock, string WireName, long UserId, long DeviceId, CancellationToken Budget);
