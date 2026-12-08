using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>The <c>If-Match</c> rules shared by every route that changes a request a manager looked at.</summary>
internal static class ConditionalRequests
{
    /// <summary>
    /// The version in an <c>If-Match</c> header: one strong entity tag, which is the quoted <c>revision</c> the API handed out.
    /// Null when there is none, or when it is anything else (a weak tag, a list, <c>*</c>), because none of those names the
    /// request the manager saw.
    /// </summary>
    internal static string? RevisionOf(string? ifMatch)
    {
        var value = ifMatch?.Trim();
        return value is { Length: > 2 } && value[0] == '"' && value[^1] == '"' && value.IndexOf('"', 1) == value.Length - 1
            ? value[1..^1]
            : null;
    }

    internal static ApiErrorResult PreconditionRequired() =>
        ApiResults.Error(StatusCodes.Status428PreconditionRequired, "precondition-required",
            "Send the revision of the request you saw in the If-Match header.");

    internal static ApiErrorResult Stale() =>
        ApiResults.Error(StatusCodes.Status412PreconditionFailed, "precondition-failed",
            "The request was changed by someone else since you loaded it; reload it and decide again");
}
