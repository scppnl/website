namespace Scpp.Shared.Firestore;

public sealed record FirestoreWriteResult(FirestoreWriteOutcome Outcome, string? UpdateTime);
