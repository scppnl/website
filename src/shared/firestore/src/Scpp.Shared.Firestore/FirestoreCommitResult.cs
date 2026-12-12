namespace Scpp.Shared.Firestore;

/// <summary>How a commit ended.</summary>
/// <param name="Outcome">Whether the writes were applied.</param>
/// <param name="UpdateTimes">
/// The new version of each written document, in the order of the writes; null for a delete. Empty unless the commit was applied.
/// </param>
public sealed record FirestoreCommitResult(FirestoreCommitOutcome Outcome, IReadOnlyList<string?> UpdateTimes);
