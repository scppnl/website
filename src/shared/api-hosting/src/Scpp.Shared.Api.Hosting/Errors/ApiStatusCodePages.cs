using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Shared.Api.Hosting.Errors;

/// <summary>
/// Gives the responses that carry an error status and nothing else (404, 405, 415, a failed bind, the 401 and 403 of the
/// authentication) the same body as every other error. Headers such as <c>WWW-Authenticate</c> stay as they are.
/// </summary>
internal static class ApiStatusCodePages
{
    internal static Task WriteAsync(StatusCodeContext context)
    {
        var status = context.HttpContext.Response.StatusCode;
        var (code, message) = ApiErrorCatalog.For(status);
        return ApiResults.Error(status, code, message).ExecuteAsync(context.HttpContext);
    }
}
