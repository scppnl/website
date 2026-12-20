using System.Text.Json.Serialization.Metadata;
using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Shared.Api.Hosting.Results;

public sealed class ApiResult<T> : IResult, IStatusCodeHttpResult
{
    private readonly JsonTypeInfo<ApiResponse<T>> typeInfo;

    internal ApiResult(int statusCode, T data, string? location, JsonTypeInfo<ApiResponse<T>> typeInfo)
    {
        StatusCode = statusCode;
        Data = data;
        Location = location;
        this.typeInfo = typeInfo;
    }

    public int? StatusCode { get; }

    public T Data { get; }

    public string? Location { get; }

    public Task ExecuteAsync(HttpContext httpContext)
    {
        if (Location is not null) {
            httpContext.Response.Headers.Location = Location;
        }

        return ApiResultWriter.WriteDataAsync(httpContext, StatusCode!.Value, Data, typeInfo);
    }
}
