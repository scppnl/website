using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>The rules that apply to a category: the saved ones, or the defaults while nobody has saved any.</summary>
internal sealed record StoredAccessPolicy
{
    /// <summary>The revision of a category that has no saved policy. Saving with it creates the policy.</summary>
    internal const string Unsaved = "unsaved";

    public required AccessRequestCategory Category { get; init; }

    public required AccessPolicyRules Rules { get; init; }

    public required string Revision { get; init; }

    public DateTimeOffset? UpdatedAt { get; init; }

    public AccessRequestPerson? UpdatedBy { get; init; }
}
