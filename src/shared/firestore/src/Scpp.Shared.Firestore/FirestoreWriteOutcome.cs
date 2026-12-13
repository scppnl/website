namespace Scpp.Shared.Firestore;

/// <summary>What became of a write that carried a precondition.</summary>
public enum FirestoreWriteOutcome
{
    /// <summary>The document was written.</summary>
    Written,

    /// <summary>A create found a document with that id already; nothing was written.</summary>
    AlreadyExists,

    /// <summary>An update found no document: it was deleted, for example when its retention ended.</summary>
    NotFound,

    /// <summary>An update found the document changed since the version it named; nothing was written.</summary>
    Changed,
}
