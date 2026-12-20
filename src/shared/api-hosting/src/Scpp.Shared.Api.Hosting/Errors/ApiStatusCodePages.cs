using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Shared.Api.Hosting.Errors;

internal static class ApiStatusCodePages
{
    internal static Task WriteAsync(StatusCodeContext context)
    {
        var status = context.HttpContext.Response.StatusCode;
        var (code, message) = ApiErrorCatalog.For(status);
        return ApiResults.Error(status, code, message).ExecuteAsync(context.HttpContext);
    }
}
