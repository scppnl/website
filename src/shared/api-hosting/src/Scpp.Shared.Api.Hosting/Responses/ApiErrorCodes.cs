namespace Scpp.Shared.Api.Hosting.Responses;

/// <summary>The codes in <see cref="ApiError.Code"/>.</summary>
public static class ApiErrorCodes
{
    public const string ValidationFailed = "validation-failed";
    public const string VerificationFailed = "verification-failed";
    public const string BadRequest = "bad-request";
    public const string Unauthorized = "unauthorized";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not-found";
    public const string MethodNotAllowed = "method-not-allowed";
    public const string Conflict = "conflict";
    public const string UnsupportedMediaType = "unsupported-media-type";
    public const string Unavailable = "unavailable";
    public const string NotImplemented = "not-implemented";
    public const string InternalError = "internal-error";
}
