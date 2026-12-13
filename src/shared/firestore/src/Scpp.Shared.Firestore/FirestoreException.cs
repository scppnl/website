namespace Scpp.Shared.Firestore;

/// <summary>
/// Firestore could not be reached or answered with something unusable. Only the category is kept, never a payload, so the
/// exception is safe to log.
/// </summary>
public sealed class FirestoreException : Exception
{
    public FirestoreException(string category, Exception? innerException = null)
        : base($"Firestore is unavailable ({category}).", innerException) =>
        Category = category;

    /// <summary>One of <c>network</c>, <c>timeout</c>, <c>provider-error</c> or <c>invalid-response</c>.</summary>
    public string Category { get; }
}
