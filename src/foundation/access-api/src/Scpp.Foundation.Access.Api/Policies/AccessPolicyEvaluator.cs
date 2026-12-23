using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>Pure. The rules and reason codes of <c>access-policy-evaluator.ts</c>, in its order.</summary>
internal static class AccessPolicyEvaluator
{
    internal static PolicyEvaluation Evaluate(
        AccessRequestCategory category, AccessPolicyRules policy, PolicyRequest request, PolicyRequester requester)
    {
        if (policy.Mode == AccessPolicyMode.Block) {
            return new(PolicyOutcome.Blocked, [PolicyReasonCodes.Blocked]);
        }

        if (policy.Mode != AccessPolicyMode.Auto) {
            return new(PolicyOutcome.Review, [PolicyReasonCodes.Manual]);
        }

        var reasons = RuleIssues(category, policy);
        if (!requester.IsGroupMember) {
            reasons.Add(PolicyReasonCodes.GroupIneligible);
        }

        if (ReachesMonthlyLimit(policy.MonthlyLimit, requester.ApprovedThisMonth)) {
            reasons.Add(PolicyReasonCodes.MonthLimit);
        }

        reasons.AddRange(RequestReasons(category, policy, request));
        return new(reasons.Count == 0 ? PolicyOutcome.Approved : PolicyOutcome.Review, reasons);
    }

    /// <summary>The reasons that need no outside data: an incomplete rule, and a request outside it.</summary>
    internal static IReadOnlyList<string> StaticReasons(AccessRequestCategory category, AccessPolicyRules policy, PolicyRequest request) =>
        [.. RuleIssues(category, policy), .. RequestReasons(category, policy, request)];

    internal static bool ReachesMonthlyLimit(int? limit, int approvedThisMonth) => limit is { } maximum && approvedThisMonth >= maximum;

    private static List<string> RuleIssues(AccessRequestCategory category, AccessPolicyRules policy)
    {
        var issues = new List<string>();
        AddWhen(issues, policy.Groups.Count == 0, PolicyReasonCodes.GroupsRequired);
        AddWhen(issues, policy.MonthlyLimit is not >= 1, PolicyReasonCodes.LimitInvalid);
        AddWhen(issues, policy.Days.Count == 0, PolicyReasonCodes.DaysRequired);
        AddWhen(issues, category != AccessRequestCategory.Camp && policy.End <= policy.Start, PolicyReasonCodes.WindowInvalid);
        AddWhen(issues, !AccessPolicyValidator.IsDuration(category, policy.MaximumDuration), PolicyReasonCodes.DurationInvalid);
        AddWhen(issues, policy.Locks.Count == 0, PolicyReasonCodes.LocksRequired);
        return issues;
    }

    private static List<string> RequestReasons(AccessRequestCategory category, AccessPolicyRules policy, PolicyRequest request)
    {
        var period = VenuePeriod.Of(request.Start, request.End);
        var reasons = period.Days.Where(day => !policy.Days.Contains(day)).Select(_ => PolicyReasonCodes.Day).ToList();
        AddWhen(reasons, category == AccessRequestCategory.Camp && period.NightCount > 0 && !policy.AllowOvernight, PolicyReasonCodes.Overnight);
        AddWhen(reasons, period.StartTime < Minutes(policy.Start) || period.EndTime > Minutes(policy.End), PolicyReasonCodes.Window);
        AddWhen(reasons, IsAtNight(period), PolicyReasonCodes.NightTime);
        AddWhen(reasons, period.Duration > Minutes(policy.MaximumDuration), PolicyReasonCodes.Duration);
        reasons.AddRange(request.Locks.Where(requested => !policy.Locks.Contains(requested)).Select(_ => PolicyReasonCodes.Lock));
        return reasons;
    }

    /// <summary>Arrival and departure lie within the daytime of 08:00 to 22:00, whatever the rule says.</summary>
    private static bool IsAtNight(VenuePeriod period)
    {
        var first = Minutes(AccessPolicyValidator.FirstMinute);
        var last = Minutes(AccessPolicyValidator.LastMinute);
        return period.StartTime < first || period.StartTime >= last || period.EndTime < first || period.EndTime > last;
    }

    private static TimeSpan Minutes(int minutes) => TimeSpan.FromMinutes(minutes);

    private static void AddWhen(List<string> reasons, bool applies, string code)
    {
        if (applies) {
            reasons.Add(code);
        }
    }
}
