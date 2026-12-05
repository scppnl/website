namespace Scpp.Foundation.Access.Api.Google;

/// <summary>Google could not be reached or answered with something unusable. Only the category is kept, never a payload.</summary>
public sealed class GoogleUnavailableException : Exception
{
    internal GoogleUnavailableException(string category, Exception? inner = null)
        : base($"Google is unavailable ({category}).", inner)
    {
        Category = category;
    }

    /// <summary>One of <c>network</c>, <c>timeout</c>, <c>provider-error</c>, <c>invalid-response</c> or <c>id-conflict</c>.</summary>
    internal string Category { get; }
}
