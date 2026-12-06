using Scpp.Shared.Api.Hosting.Errors;
using Scpp.Shared.Api.Hosting.Tracing;

namespace Scpp.Shared.Api.Hosting.Hosting;

public static class ApiHostingExtensions
{
    /// <summary>
    /// Puts the trace id on every response and turns every error into the envelope. Call it right after
    /// <c>UseApiRequestLogging</c> and before <c>UseCors</c>, so that what comes later (CORS, authentication, the endpoints) is covered,
    /// and the request log still sees the final status.
    /// </summary>
    public static WebApplication UseApiHosting(this WebApplication app)
    {
        app.Use(static (context, next) =>
        {
            context.Response.OnStarting(static state =>
            {
                var httpContext = (HttpContext)state;
                httpContext.Response.Headers[ApiHeaders.TraceId] = ApiTraceId.Current(httpContext);
                return Task.CompletedTask;
            }, context);
            return next(context);
        });

        var exceptions = new ApiExceptionMiddleware(app.Services.GetRequiredService<ILogger<ApiExceptionMiddleware>>());
        app.Use(exceptions.InvokeAsync);
        app.UseStatusCodePages(ApiStatusCodePages.WriteAsync);
        return app;
    }
}
