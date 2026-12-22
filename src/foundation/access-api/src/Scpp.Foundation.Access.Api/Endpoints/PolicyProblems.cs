using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>The code is what the request form tells apart.</summary>
internal static class PolicyProblems
{
    internal static ApiErrorResult CategoryBlocked() =>
        ApiResults.Error(StatusCodes.Status409Conflict, "category-blocked",
            "No access can be requested in this category at the moment.");
}
