namespace Scpp.Shared.Firestore;

public enum FirestoreCommitOutcome
{
    Committed,

    /// <summary>Firestore does not say which write was not applied.</summary>
    NotApplied,
}
