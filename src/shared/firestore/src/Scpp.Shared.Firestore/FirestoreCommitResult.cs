namespace Scpp.Shared.Firestore;

public sealed record FirestoreCommitResult(FirestoreCommitOutcome Outcome, IReadOnlyList<string?> UpdateTimes);
