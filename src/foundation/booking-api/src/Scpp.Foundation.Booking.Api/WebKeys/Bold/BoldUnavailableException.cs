namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>
/// Bold could not be reached, refused the API key or answered with something unusable. Only the category is kept in the message, never
/// a payload; for a refusal Bold itself gave, the HTTP status and its error code (a short identifier, never its message) are kept to log.
/// </summary>
public sealed class BoldUnavailableException : Exception
{
    internal BoldUnavailableException(string category, Exception? inner = null)
        : this(category, null, null, inner)
    {
    }

    internal BoldUnavailableException(string category, int? providerStatus, string? providerCode, Exception? inner = null)
        : base($"Bold is unavailable ({category}).", inner)
    {
        Category = category;
        ProviderStatus = providerStatus;
        ProviderCode = providerCode;
    }

    /// <summary>One of <c>network</c>, <c>timeout</c>, <c>unauthorized</c>, <c>provider-error</c> or <c>invalid-response</c>.</summary>
    internal string Category { get; }

    /// <summary>The HTTP status Bold answered with, when it answered with an error.</summary>
    internal int? ProviderStatus { get; }

    /// <summary>The <c>code</c> of Bold's error body when it is a plain identifier; null when there is none or it is not one.</summary>
    internal string? ProviderCode { get; }
}
