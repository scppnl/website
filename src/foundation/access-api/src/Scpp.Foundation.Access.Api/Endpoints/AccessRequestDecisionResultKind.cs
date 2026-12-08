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

    /// <summary>The request is not at the version the manager saw (somebody changed it since), so nothing was written.</summary>
    Stale,

    /// <summary>The request is to be approved, but Bold has no user with the requester's e-mail address. Nothing was written.</summary>
    BoldUserNotFound,

    /// <summary>The request is to be approved, but Bold has several users with the requester's e-mail address. Nothing was written.</summary>
    BoldUserAmbiguous,

    /// <summary>The request is to be approved, but Bold could not be asked who the requester is. Nothing was written.</summary>
    BoldUnavailable,

    /// <summary>The store could not be reached or answered with something unusable.</summary>
    Unavailable,
}
