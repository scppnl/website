namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>How an attempt to change the decision on a request ended.</summary>
internal enum AccessRequestDecisionResultKind
{
    /// <summary>The decision is as asked, whether it was written now or was in place already.</summary>
    Applied,

    /// <summary>There is no such request, or (for a withdrawal) it has no decision.</summary>
    NotFound,

    /// <summary>The manager made the request themselves; someone else has to decide.</summary>
    OwnRequest,

    /// <summary>Other managers kept changing the request while this one tried, so nothing was written.</summary>
    Conflict,

    /// <summary>The store could not be reached or answered with something unusable.</summary>
    Unavailable,
}
