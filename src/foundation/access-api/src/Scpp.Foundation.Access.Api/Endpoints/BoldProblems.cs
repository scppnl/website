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

    /// <summary>Bold could not be reached or refused the API key. Nothing was saved when this answers a decision.</summary>
    internal static ApiErrorResult Unavailable() =>
        ApiResults.Error(StatusCodes.Status502BadGateway, "bold-unavailable", "Bold could not be reached.");

    /// <summary>A decision is saved, but at least one lock in Bold is not in line with it yet.</summary>
    internal static ApiErrorResult LockAccessFailed() =>
        ApiResults.Error(StatusCodes.Status502BadGateway, "lock-access-failed",
            "The decision is saved, but access in Bold is not in line with it yet; try again.");
}
