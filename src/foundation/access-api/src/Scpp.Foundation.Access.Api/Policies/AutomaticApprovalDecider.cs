using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.Decisions;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>
/// The part of an automatic approval that has to hold at the moment the request is stored, so it is read in that transaction: two
/// requests submitted at once cannot both take the last place of the month, and a policy saved meanwhile is not passed by.
/// </summary>
internal sealed class AutomaticApprovalDecider(
    AccessPolicyStore policies, ApprovedRequestCounter approvals, AccessEmailSettings settings, TimeProvider clock,
    ILogger<AutomaticApprovalDecider> logger)
{
    /// <summary>The name recorded as who decided. Older API versions and pages expect somebody.</summary>
    internal const string ActorName = "Toegangsbeleid";

    /// <summary>The request as it is to be stored: approved, or still pending.</summary>
    internal async Task<AccessRequestRecord> DecideAsync(
        AccessRequestRecord pending, AutomaticApproval approval, FirestoreTransaction transaction, CancellationToken cancellationToken)
    {
        if (await policies.ReadRevisionAsync(approval.Category, transaction, cancellationToken) != approval.PolicyRevision) {
            return LeftToTheBoard(pending, PolicyReasonCodes.PolicyChanged);
        }

        var approved = await approvals.CountAsync(pending, transaction, cancellationToken);
        if (AccessPolicyEvaluator.ReachesMonthlyLimit(approval.MonthlyLimit, approved)) {
            return LeftToTheBoard(pending, PolicyReasonCodes.MonthLimit);
        }

        // A period that just passed is still accepted as a request, but nothing can be shared for it any more.
        var now = clock.GetUtcNow();
        if (pending.End <= now) {
            return LeftToTheBoard(pending, PolicyReasonCodes.PeriodEnded);
        }

        var decided = AccessRequestDecisions.ApproveAutomatically(pending, new(settings.From, ActorName), now);
        // No locks yet: the user is stored before the first share is made, as for a manager's approval.
        return decided with { LockAccess = new AccessRequestLockAccessRecord { BoldUserId = approval.BoldUserId, Locks = [] } };
    }

    private AccessRequestRecord LeftToTheBoard(AccessRequestRecord pending, string reason)
    {
        logger.LogInformation("Access request in {Category} is left to the board: {ReasonCodes}", pending.Category, reason);
        return pending;
    }
}
