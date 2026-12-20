namespace Scpp.Foundation.Auth.Api.Google;

public sealed class GoogleUnavailableException : Exception
{
    internal GoogleUnavailableException(GoogleFailureCategory category, GoogleOperation operation, Exception? inner = null)
        : base("Google sign-in is unavailable.", inner)
    {
        Category = category;
        Operation = operation;
    }

    internal GoogleUnavailableException(GoogleOperation operation, int statusCode, string? errorStatus)
        : this(GoogleFailureCategory.ProviderError, operation)
    {
        StatusCode = statusCode;
        ErrorStatus = errorStatus;
    }

    internal GoogleFailureCategory Category { get; }

    internal GoogleOperation Operation { get; }

    internal int? StatusCode { get; }

    internal string? ErrorStatus { get; }
}
