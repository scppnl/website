namespace Scpp.Shared.Firestore;

public enum FirestoreWriteOutcome
{
    Written,

    AlreadyExists,

    NotFound,

    Changed,
}
