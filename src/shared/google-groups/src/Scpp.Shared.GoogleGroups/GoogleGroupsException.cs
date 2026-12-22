namespace Scpp.Shared.GoogleGroups;

/// <summary>
/// The groups could not be determined; a caller must not grant anything then. Only the category, the call, the status code and
/// Google's error word are kept, never a payload or an address, so it is safe to log.
/// </summary>
public sealed class GoogleGroupsException : Exception
{
    internal GoogleGroupsException(GoogleGroupsFailureCategory category, GoogleGroupsOperation operation, Exception? inner = null)
        : base("Google group lookup is unavailable.", inner)
    {
        Category = category;
        Operation = operation;
    }

    internal GoogleGroupsException(GoogleGroupsOperation operation, int statusCode, string? errorStatus)
        : this(GoogleGroupsFailureCategory.ProviderError, operation)
    {
        StatusCode = statusCode;
        ErrorStatus = errorStatus;
    }

    public GoogleGroupsFailureCategory Category { get; }

    public GoogleGroupsOperation Operation { get; }

    public int? StatusCode { get; }

    /// <summary>Google's error word, such as <c>PERMISSION_DENIED</c>.</summary>
    public string? ErrorStatus { get; }
}
