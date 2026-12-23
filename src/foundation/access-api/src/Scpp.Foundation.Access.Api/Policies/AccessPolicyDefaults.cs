using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>
/// What applies to a category nobody has saved. A manager decides every request and no group is chosen, so nothing is approved or
/// refused until somebody saves a rule.
/// </summary>
internal static class AccessPolicyDefaults
{
    private const int Hour = 60;

    private static readonly AccessPolicyRules Ordinary = new()
    {
        Mode = AccessPolicyMode.Review,
        Groups = [],
        MonthlyLimit = 2,
        Days = [0, 1, 2, 3, 4, 5, 6],
        Start = 9 * Hour,
        End = 17 * Hour,
        MaximumDuration = 4 * Hour,
        Locks = [AccessLockId.FrontDoorLargeBuilding, AccessLockId.FrontDoorSmallBuilding],
        AllowOvernight = false,
    };

    internal static StoredAccessPolicy For(AccessRequestCategory category) => new()
    {
        Category = category,
        Rules = Rules(category),
        Revision = StoredAccessPolicy.Unsaved,
    };

    private static AccessPolicyRules Rules(AccessRequestCategory category) => category switch
    {
        AccessRequestCategory.RegularMeeting => Ordinary with { Days = [5], MonthlyLimit = 4 },
        AccessRequestCategory.Camp => Ordinary with { Days = [4, 5, 6], End = 18 * Hour, MaximumDuration = AccessPolicyValidator.CampMaximum },
        AccessRequestCategory.Programme => Ordinary with { Days = [4, 5], Start = 16 * Hour, End = 21 * Hour, MaximumDuration = 2 * Hour },
        _ => Ordinary,
    };
}
