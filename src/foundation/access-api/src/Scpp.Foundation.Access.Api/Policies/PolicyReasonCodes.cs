namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>The codes of <c>access-policy-evaluator.ts</c>, so both evaluators can be tested against the same cases.</summary>
internal static class PolicyReasonCodes
{
    internal const string Blocked = "blocked";
    internal const string Manual = "manual";
    internal const string GroupsRequired = "groups-required";
    internal const string LimitInvalid = "limit-invalid";
    internal const string DaysRequired = "days-required";
    internal const string WindowInvalid = "window-invalid";
    internal const string DurationInvalid = "duration-invalid";
    internal const string LocksRequired = "locks-required";
    internal const string GroupIneligible = "group-ineligible";
    internal const string MonthLimit = "month-limit";
    internal const string Day = "day";
    internal const string Overnight = "overnight";
    internal const string Window = "window";
    internal const string NightTime = "night-time";
    internal const string Duration = "duration";
    internal const string Lock = "lock";

    /// <summary>Not a rule of the policy: Bold did not give one user to grant access to.</summary>
    internal const string BoldUser = "bold-user";

    /// <summary>Not a rule of the policy: it was changed while the request was being stored.</summary>
    internal const string PolicyChanged = "policy-changed";

    /// <summary>Not a rule of the policy: there is no access left to grant when the request is stored.</summary>
    internal const string PeriodEnded = "period-ended";
}
