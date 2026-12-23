using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

internal static class ConditionalRequests
{
    /// <summary>Anything else (a weak tag, a list, <c>*</c>) is not a version, because none of those names the request the manager saw.</summary>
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

    internal static ApiErrorResult PolicyPreconditionRequired() =>
        ApiResults.Error(StatusCodes.Status428PreconditionRequired, "precondition-required",
            "Send the revision of the policy you saw in the If-Match header.");

    internal static ApiErrorResult PolicyStale() =>
        ApiResults.Error(StatusCodes.Status412PreconditionFailed, "precondition-failed",
            "The policy was changed by someone else since you loaded it; reload it and save again");
}
