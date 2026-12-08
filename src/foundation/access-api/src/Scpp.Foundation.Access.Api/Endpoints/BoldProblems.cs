using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>The answers for a request whose smart-lock access could not be set up. The codes are what the manager page tells apart.</summary>
internal static class BoldProblems
{
    /// <summary>Nothing was saved: the requester is not a Bold user of the organization (by e-mail address).</summary>
    internal static ApiErrorResult UserNotFound() =>
        ApiResults.Error(StatusCodes.Status409Conflict, "bold-user-not-found",
            "Bold has no user with the requester's e-mail address; no access can be set up. Users are never created by this API.");

    /// <summary>Nothing was saved: more than one Bold user has the requester's e-mail address.</summary>
    internal static ApiErrorResult UserAmbiguous() =>
        ApiResults.Error(StatusCodes.Status409Conflict, "bold-user-ambiguous",
            "Bold has more than one user with the requester's e-mail address; no access can be set up.");

    /// <summary>Nothing was saved: the requester's e-mail address now belongs to another Bold user than the one the request's shares were made for.</summary>
    internal static ApiErrorResult UserChanged() =>
        ApiResults.Error(StatusCodes.Status409Conflict, "bold-user-changed",
            "The Bold user with the requester's e-mail address is not the one this request was shared with. Reject or withdraw the request first, so the old access is removed, then approve it again.");

    /// <summary>Nothing was saved: the period starts or ends in the hour that occurs twice when summer time ends, which Bold cannot be told apart.</summary>
    internal static ApiErrorResult PeriodNotSupported() =>
        ApiResults.Error(StatusCodes.Status409Conflict, "period-not-supported",
            "The period starts or ends in the hour that occurs twice when summer time ends, which Bold cannot take. Reject the request and ask for another time.");

    /// <summary>Bold could not be reached or refused the API key. Nothing was saved when this answers a decision.</summary>
    internal static ApiErrorResult Unavailable() =>
        ApiResults.Error(StatusCodes.Status502BadGateway, "bold-unavailable", "Bold could not be reached.");

    /// <summary>A decision is saved, but at least one lock in Bold is not in line with it yet.</summary>
    internal static ApiErrorResult LockAccessFailed() =>
        ApiResults.Error(StatusCodes.Status502BadGateway, "lock-access-failed",
            "The decision is saved, but access in Bold is not in line with it yet; try again.");
}
