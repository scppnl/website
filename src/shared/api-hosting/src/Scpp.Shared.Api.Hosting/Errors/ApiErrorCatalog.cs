using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Shared.Api.Hosting.Errors;

/// <summary>The code and the message of the errors the framework produces without a body.</summary>
internal static class ApiErrorCatalog
{
    internal static (string Code, string Message) For(int status) => status switch
    {
        StatusCodes.Status400BadRequest => (ApiErrorCodes.BadRequest, "The request could not be read."),
        StatusCodes.Status401Unauthorized => (ApiErrorCodes.Unauthorized, "Sign in to continue."),
        StatusCodes.Status403Forbidden => (ApiErrorCodes.Forbidden, "You are not allowed to do this."),
        StatusCodes.Status404NotFound => (ApiErrorCodes.NotFound, "Not found."),
        StatusCodes.Status405MethodNotAllowed => (ApiErrorCodes.MethodNotAllowed, "This method is not allowed here."),
        StatusCodes.Status409Conflict => (ApiErrorCodes.Conflict, "The request conflicts with the current state."),
        StatusCodes.Status415UnsupportedMediaType => (ApiErrorCodes.UnsupportedMediaType, "Send the request as application/json."),
        StatusCodes.Status501NotImplemented => (ApiErrorCodes.NotImplemented, "Not implemented."),
        StatusCodes.Status503ServiceUnavailable => (ApiErrorCodes.Unavailable, "The service is temporarily unavailable."),
        >= 500 => (ApiErrorCodes.InternalError, "An unexpected error occurred."),
        _ => (ApiErrorCodes.BadRequest, "The request could not be processed."),
    };
}
