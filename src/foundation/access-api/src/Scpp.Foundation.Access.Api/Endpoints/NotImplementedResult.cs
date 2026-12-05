using Microsoft.AspNetCore.Http.HttpResults;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>The answer of every endpoint whose logic is not written yet: authentication and routing are final, the work is not.</summary>
internal static class NotImplementedResult
{
    internal static ProblemHttpResult Create() =>
        TypedResults.Problem(statusCode: StatusCodes.Status501NotImplemented, title: "Not implemented");
}
