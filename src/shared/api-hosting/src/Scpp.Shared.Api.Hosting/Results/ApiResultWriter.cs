using System.Text.Json.Serialization.Metadata;
using Scpp.Shared.Api.Hosting.Responses;
using Scpp.Shared.Api.Hosting.Serialization;
using Scpp.Shared.Api.Hosting.Tracing;

namespace Scpp.Shared.Api.Hosting.Results;

internal static class ApiResultWriter
{
    /// <summary>Writes data in the envelope. The type info is explicit, so nothing is looked up by reflection.</summary>
    internal static Task WriteDataAsync<T>(HttpContext context, int statusCode, T data, JsonTypeInfo<ApiResponse<T>> typeInfo) =>
        WriteAsync(context, statusCode, new ApiResponse<T> { Data = data, Trace = TraceOf(context) }, typeInfo);

    internal static Task WriteEmptyAsync(HttpContext context) =>
        WriteAsync(context, StatusCodes.Status200OK, new ApiResponse<ApiNoData> { Trace = TraceOf(context) },
            ApiHostingJsonContext.Default.ApiResponseApiNoData);

    internal static Task WriteErrorAsync(HttpContext context, ApiError error) =>
        WriteAsync(context, error.Status, new ApiResponse<ApiNoData> { Error = error, Trace = TraceOf(context) },
            ApiHostingJsonContext.Default.ApiResponseApiNoData);

    private static ApiTrace TraceOf(HttpContext context) => new() { TraceId = ApiTraceId.Current(context) };

    private static Task WriteAsync<T>(HttpContext context, int statusCode, ApiResponse<T> body, JsonTypeInfo<ApiResponse<T>> typeInfo)
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(body, typeInfo, null, context.RequestAborted);
    }
}
