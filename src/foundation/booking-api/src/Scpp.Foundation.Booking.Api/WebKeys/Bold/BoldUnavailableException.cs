namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>Only the category is kept in the message, never a payload; for a refusal Bold itself gave, the HTTP status and its error code (a short identifier, never its message) are kept to log.</summary>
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

    internal string Category { get; }

    internal int? ProviderStatus { get; }

    internal string? ProviderCode { get; }
}
