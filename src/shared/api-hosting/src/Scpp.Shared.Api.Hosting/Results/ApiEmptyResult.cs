namespace Scpp.Shared.Api.Hosting.Results;

/// <summary>It takes the place of 204, which has no body to carry the trace.</summary>
public sealed class ApiEmptyResult : IResult, IStatusCodeHttpResult
{
    internal ApiEmptyResult()
    {
    }

    public int? StatusCode => StatusCodes.Status200OK;

    public Task ExecuteAsync(HttpContext httpContext) => ApiResultWriter.WriteEmptyAsync(httpContext);
}
