namespace Scpp.Shared.Firestore;

/// <summary>Only the category is kept, never a payload, so the exception is safe to log.</summary>
public sealed class FirestoreException : Exception
{
    public FirestoreException(string category, Exception? innerException = null)
        : base($"Firestore is unavailable ({category}).", innerException) =>
        Category = category;

    public string Category { get; }
}
