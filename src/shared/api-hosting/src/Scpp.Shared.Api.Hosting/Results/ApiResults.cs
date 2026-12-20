using System.Text.Json.Serialization.Metadata;
using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Shared.Api.Hosting.Results;

/// <summary>
/// The serialization info of the data is passed in: a type missing from an API's JSON context is a compile error here, not a
/// failure that only shows in the Native AOT build.
/// </summary>
public static class ApiResults
{
    private static readonly ApiEmptyResult EmptyResult = new();

    public static ApiResult<T> Ok<T>(T data, JsonTypeInfo<ApiResponse<T>> typeInfo) =>
        new(StatusCodes.Status200OK, data, location: null, typeInfo);

    public static ApiResult<T> Created<T>(string location, T data, JsonTypeInfo<ApiResponse<T>> typeInfo) =>
        new(StatusCodes.Status201Created, data, location, typeInfo);

    public static ApiEmptyResult Empty() => EmptyResult;

    public static ApiErrorResult Error(int status, string code, string message) =>
        Error(status, code, message, null);

    public static ApiErrorResult Error(int status, string code, string message, IReadOnlyDictionary<string, string[]>? fields) =>
        new(new ApiError { Status = status, Code = code, Message = message, Fields = fields });

    public static ApiErrorResult Validation(IReadOnlyDictionary<string, string[]> fields, string message = "One or more fields are not valid.") =>
        new(new ApiError { Status = StatusCodes.Status400BadRequest, Code = ApiErrorCodes.ValidationFailed, Message = message, Fields = fields });

    public static ApiErrorResult NotFound(string message = "Not found.") =>
        Error(StatusCodes.Status404NotFound, ApiErrorCodes.NotFound, message);

    public static ApiErrorResult Unauthorized(string message = "Sign in to continue.") =>
        Error(StatusCodes.Status401Unauthorized, ApiErrorCodes.Unauthorized, message);

    public static ApiErrorResult Forbidden(string message) =>
        Error(StatusCodes.Status403Forbidden, ApiErrorCodes.Forbidden, message);

    public static ApiErrorResult VerificationFailed(string message) =>
        Error(StatusCodes.Status403Forbidden, ApiErrorCodes.VerificationFailed, message);

    public static ApiErrorResult Conflict(string message) =>
        Error(StatusCodes.Status409Conflict, ApiErrorCodes.Conflict, message);

    public static ApiErrorResult Unavailable(string message) =>
        Error(StatusCodes.Status503ServiceUnavailable, ApiErrorCodes.Unavailable, message);
}
