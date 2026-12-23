using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>
/// A request that the rules and the group membership allow to be approved. The policy's revision and the month limit are checked
/// again in the transaction that stores it.
/// </summary>
internal sealed record AutomaticApproval(AccessRequestCategory Category, string PolicyRevision, int MonthlyLimit, long BoldUserId);
