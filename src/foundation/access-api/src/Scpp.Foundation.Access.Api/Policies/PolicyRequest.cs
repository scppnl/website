using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>What the rules look at in a request that has passed validation.</summary>
internal sealed record PolicyRequest(IReadOnlyList<AccessLockId> Locks, DateTimeOffset Start, DateTimeOffset End);
