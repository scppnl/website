using System.Text.Json.Serialization.Metadata;
using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Shared.Api.Hosting.Results;

/// <summary>
/// The results every endpoint returns, so every response has the same body. The serialization info of the data is passed in: a
/// type missing from an API's JSON context is a compile error here, not a failure that only shows in the Native AOT build.
/// </summary>
public static class ApiResults
{
    private static readonly ApiEmptyResult EmptyResult = new();

    public static ApiResult<T> Ok<T>(T data, JsonTypeInfo<ApiResponse<T>> typeInfo) =>
        new(StatusCodes.Status200OK, data, location: null, typeInfo);

    public static ApiResult<T> Created<T>(string location, T data, JsonTypeInfo<ApiResponse<T>> typeInfo) =>
        new(StatusCodes.Status201Created, data, location, typeInfo);

    /// <summary>200 without data, for what used to answer 204.</summary>
    public static ApiEmptyResult Empty() => EmptyResult;

    /// <summary>An error with its own code and a message for a person.</summary>
    public static ApiErrorResult Error(int status, string code, string message) =>
        Error(status, code, message, null);

    /// <summary>An error with its own code that also says which fields it is about, as <c>validation-failed</c> does.</summary>
    public static ApiErrorResult Error(int status, string code, string message, IReadOnlyDictionary<string, string[]>? fields) =>
        new(new ApiError { Status = status, Code = code, Message = message, Fields = fields });

    /// <summary>400 for invalid input, with what is wrong per field.</summary>
    public static ApiErrorResult Validation(IReadOnlyDictionary<string, string[]> fields, string message = "One or more fields are not valid.") =>
        new(new ApiError { Status = StatusCodes.Status400BadRequest, Code = ApiErrorCodes.ValidationFailed, Message = message, Fields = fields });

    public static ApiErrorResult NotFound(string message = "Not found.") =>
        Error(StatusCodes.Status404NotFound, ApiErrorCodes.NotFound, message);

    public static ApiErrorResult Unauthorized(string message = "Sign in to continue.") =>
        Error(StatusCodes.Status401Unauthorized, ApiErrorCodes.Unauthorized, message);

    public static ApiErrorResult Forbidden(string message) =>
        Error(StatusCodes.Status403Forbidden, ApiErrorCodes.Forbidden, message);

    /// <summary>403 for a verification (such as a captcha) that failed.</summary>
    public static ApiErrorResult VerificationFailed(string message) =>
        Error(StatusCodes.Status403Forbidden, ApiErrorCodes.VerificationFailed, message);

    public static ApiErrorResult Conflict(string message) =>
        Error(StatusCodes.Status409Conflict, ApiErrorCodes.Conflict, message);

    /// <summary>503 for a dependency (a Google API, the mail service) that could not be reached or gave an unusable answer.</summary>
    public static ApiErrorResult Unavailable(string message) =>
        Error(StatusCodes.Status503ServiceUnavailable, ApiErrorCodes.Unavailable, message);
}
