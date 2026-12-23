using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.GoogleGroups;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>
/// Everything about an automatic approval that is decided before the request is stored. Any doubt goes to the board: an incomplete
/// rule, a request outside it, Google failing or being slow, or no single Bold user is never an error and never an approval.
/// </summary>
internal sealed class AutomaticApprovalCheck(
    BoldRequesterCheck bold, GoogleGroupsClient groups, PolicyBudgets budgets, ILogger<AutomaticApprovalCheck> logger)
{
    internal async Task<SubmissionCheck> CheckAsync(
        StoredAccessPolicy policy, PolicyRequest request, string email, CancellationToken cancellationToken)
    {
        // Bold and Google are asked at the same time: the member is waiting.
        var membership = IsEligibleMemberAsync(policy, request, email, cancellationToken);
        var lookup = bold.CheckAsync(email, cancellationToken);
        await Task.WhenAll(membership, lookup);
        var requester = await lookup;
        if (requester.HasNoUser || !await membership) {
            return new() { HasNoBoldUser = requester.HasNoUser };
        }

        if (requester.UserId is not { } userId) {
            LogForTheBoard(policy, [PolicyReasonCodes.BoldUser]);
            return new() { HasNoBoldUser = false };
        }

        // The rules passed, so the limit is there.
        return new()
        {
            HasNoBoldUser = false,
            Approval = new(policy.Category, policy.Revision, policy.Rules.MonthlyLimit!.Value, userId),
        };
    }

    /// <summary>Google is only asked for a request that every other rule allows.</summary>
    private async Task<bool> IsEligibleMemberAsync(
        StoredAccessPolicy policy, PolicyRequest request, string email, CancellationToken cancellationToken)
    {
        if (policy.Rules.Mode != AccessPolicyMode.Auto) {
            return false;
        }

        var reasons = AccessPolicyEvaluator.StaticReasons(policy.Category, policy.Rules, request);
        if (reasons.Count > 0) {
            LogForTheBoard(policy, reasons);
            return false;
        }

        return await IsMemberAsync(policy, email, cancellationToken);
    }

    private async Task<bool> IsMemberAsync(StoredAccessPolicy policy, string email, CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(budgets.Groups);
        try {
            if (await groups.IsMemberOfAnyAsync(email, policy.Rules.Groups, budget.Token)) {
                return true;
            }

            LogForTheBoard(policy, [PolicyReasonCodes.GroupIneligible]);
        } catch (GoogleGroupsException exception) {
            logger.LogWarning(exception,
                "Group membership could not be checked, the board decides: {FailureCategory} in {GoogleOperation} with status {GoogleStatus} {GoogleErrorStatus}",
                exception.Category, exception.Operation, exception.StatusCode, exception.ErrorStatus);
        } catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            logger.LogWarning(exception, "Group membership could not be checked, the board decides: {FailureCategory}",
                GoogleGroupsFailureCategory.Timeout);
        }

        return false;
    }

    private void LogForTheBoard(StoredAccessPolicy policy, IReadOnlyList<string> reasons) =>
        logger.LogInformation("Access request in {Category} ({PolicyMode}) is left to the board: {ReasonCodes}",
            policy.Category, policy.Rules.Mode, string.Join(',', reasons));
}
