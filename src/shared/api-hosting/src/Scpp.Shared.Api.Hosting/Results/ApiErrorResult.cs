using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Shared.Api.Hosting.Results;

/// <summary>A failed response: the status code of the error, and the error in the envelope.</summary>
public sealed class ApiErrorResult : IResult, IStatusCodeHttpResult
{
    internal ApiErrorResult(ApiError error) => Error = error;

    public ApiError Error { get; }

    public int? StatusCode => Error.Status;

    public Task ExecuteAsync(HttpContext httpContext) => ApiResultWriter.WriteErrorAsync(httpContext, Error);
}
