using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Policies;

internal static class AccessPolicyMapping
{
    internal static AccessPolicyDto ToDto(this StoredAccessPolicy policy) => new()
    {
        Category = policy.Category,
        Mode = policy.Rules.Mode,
        Groups = policy.Rules.Groups,
        MonthlyLimit = policy.Rules.MonthlyLimit,
        Days = policy.Rules.Days,
        Start = policy.Rules.Start,
        End = policy.Rules.End,
        MaximumDuration = policy.Rules.MaximumDuration,
        Locks = policy.Rules.Locks,
        AllowOvernight = policy.Rules.AllowOvernight,
        Revision = policy.Revision,
        UpdatedAt = policy.UpdatedAt,
        UpdatedBy = policy.UpdatedBy is { } person ? new AccessRequestPersonDto { Email = person.Email, Name = person.Name } : null,
    };
}
