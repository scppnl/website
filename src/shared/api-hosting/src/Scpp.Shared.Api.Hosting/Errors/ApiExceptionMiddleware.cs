using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Shared.Api.Hosting.Errors;

/// <summary>
/// Turns an exception that nothing handled into an error response in the envelope, without a word of the exception in it. The
/// exception is logged, once, here. Headers already set stay, so a CORS response keeps its CORS headers.
/// </summary>
internal sealed class ApiExceptionMiddleware(ILogger<ApiExceptionMiddleware> logger)
{
    internal async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try {
            await next(context);
        } catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) {
            // The client went away; nobody is left to answer. Once the headers are sent the status can no longer change, and
            // setting it would throw and be logged as a server error.
            if (!context.Response.HasStarted) {
                context.Response.StatusCode = 499;
            }
        } catch (Exception exception) when (!context.Response.HasStarted) {
            var status = exception is BadHttpRequestException badRequest ? badRequest.StatusCode : StatusCodes.Status500InternalServerError;
            if (status >= StatusCodes.Status500InternalServerError) {
                logger.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path.Value);
            } else {
                logger.LogWarning(exception, "Bad request for {Method} {Path}", context.Request.Method, context.Request.Path.Value);
            }

            context.Response.Headers.Remove(HeaderNames.Location);
            context.Response.ContentLength = null;
            var (code, message) = ApiErrorCatalog.For(status);
            await ApiResults.Error(status, code, message).ExecuteAsync(context);
        }
    }
}
