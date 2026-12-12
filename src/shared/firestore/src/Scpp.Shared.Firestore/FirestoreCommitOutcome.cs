namespace Scpp.Shared.Firestore;

/// <summary>What became of a commit. A commit is all or nothing.</summary>
public enum FirestoreCommitOutcome
{
    /// <summary>Every write was applied.</summary>
    Committed,

    /// <summary>
    /// A precondition failed, or a document an update named is gone, or Firestore aborted the commit because of a concurrent
    /// one. Nothing was written. Firestore does not say which write it was, so read the documents to find out.
    /// </summary>
    NotApplied,
}
