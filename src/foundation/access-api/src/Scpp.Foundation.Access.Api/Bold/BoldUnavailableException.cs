namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>Bold could not be reached, refused the API key or answered with something unusable. Only the category is kept, never a payload.</summary>
public sealed class BoldUnavailableException : Exception
{
    internal BoldUnavailableException(string category, Exception? inner = null)
        : base($"Bold is unavailable ({category}).", inner)
    {
        Category = category;
    }

    /// <summary>One of <c>network</c>, <c>timeout</c>, <c>unauthorized</c>, <c>provider-error</c> or <c>invalid-response</c>.</summary>
    internal string Category { get; }
}
