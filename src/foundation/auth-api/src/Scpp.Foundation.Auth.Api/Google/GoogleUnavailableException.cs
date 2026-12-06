namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>Google could not be reached or answered unusably; the sign-in can be retried.</summary>
public sealed class GoogleUnavailableException : Exception
{
    internal GoogleUnavailableException(GoogleFailureCategory category, GoogleOperation operation, Exception? inner = null)
        : base("Google sign-in is unavailable.", inner)
    {
        Category = category;
        Operation = operation;
    }

    /// <summary>Google answered with an error status.</summary>
    internal GoogleUnavailableException(GoogleOperation operation, int statusCode, string? errorStatus)
        : this(GoogleFailureCategory.ProviderError, operation)
    {
        StatusCode = statusCode;
        ErrorStatus = errorStatus;
    }

    internal GoogleFailureCategory Category { get; }

    internal GoogleOperation Operation { get; }

    /// <summary>The HTTP status of the answer, when there was one.</summary>
    internal int? StatusCode { get; }

    /// <summary>Google's status word for the error (for example <c>PERMISSION_DENIED</c>), when the answer had one.</summary>
    internal string? ErrorStatus { get; }
}
