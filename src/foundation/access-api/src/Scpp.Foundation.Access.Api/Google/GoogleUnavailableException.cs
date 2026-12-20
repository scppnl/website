namespace Scpp.Foundation.Access.Api.Google;

/// <summary>Only the category is kept, never a payload.</summary>
public sealed class GoogleUnavailableException : Exception
{
    internal GoogleUnavailableException(string category, Exception? inner = null)
        : base($"Google is unavailable ({category}).", inner)
    {
        Category = category;
    }

    internal string Category { get; }
}
