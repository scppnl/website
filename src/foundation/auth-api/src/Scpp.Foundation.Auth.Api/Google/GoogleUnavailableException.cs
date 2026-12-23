using Scpp.Shared.GoogleGroups;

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

    internal int? StatusCode { get; private init; }

    internal string? ErrorStatus { get; private init; }

    /// <summary>The same failure as the shared group lookup saw it, so the answers and the log fields of this API do not depend on the library.</summary>
    internal static GoogleUnavailableException From(GoogleGroupsException exception) =>
        new(CategoryOf(exception.Category), OperationOf(exception.Operation), exception)
        {
            StatusCode = exception.StatusCode,
            ErrorStatus = exception.ErrorStatus,
        };

    private static GoogleFailureCategory CategoryOf(GoogleGroupsFailureCategory category) => category switch
    {
        GoogleGroupsFailureCategory.Network => GoogleFailureCategory.Network,
        GoogleGroupsFailureCategory.Timeout => GoogleFailureCategory.Timeout,
        GoogleGroupsFailureCategory.ProviderError => GoogleFailureCategory.ProviderError,
        _ => GoogleFailureCategory.InvalidResponse,
    };

    private static GoogleOperation OperationOf(GoogleGroupsOperation operation) => operation switch
    {
        GoogleGroupsOperation.MetadataToken => GoogleOperation.MetadataToken,
        GoogleGroupsOperation.GroupsLookup => GoogleOperation.GroupsLookup,
        GoogleGroupsOperation.GroupsGet => GoogleOperation.GroupsGet,
        _ => GoogleOperation.MembershipsList,
    };
}
