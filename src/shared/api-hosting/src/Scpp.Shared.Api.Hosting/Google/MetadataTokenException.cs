namespace Scpp.Shared.Api.Hosting.Google;

/// <summary>The category is safe to log; nothing from the response is kept.</summary>
public sealed class MetadataTokenException : Exception
{
    public MetadataTokenException(string category, Exception? innerException = null)
        : base($"The Google metadata server gave no access token: {category}.", innerException) =>
        Category = category;

    public string Category { get; }
}
