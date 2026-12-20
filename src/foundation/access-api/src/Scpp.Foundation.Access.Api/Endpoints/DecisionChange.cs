using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Endpoints;

internal sealed record DecisionChange
{
    public required Func<AccessRequestRecord, AccessRequestPerson, AccessRequestChange?> Apply { get; init; }

    public bool NeedsBoldUser { get; init; }
}
