namespace Scpp.Shared.Firestore;

/// <summary>How a write ended, with the version of the document it left behind.</summary>
/// <param name="Outcome">What became of the write.</param>
/// <param name="UpdateTime">Firestore's <c>updateTime</c> after the write; null unless <paramref name="Outcome"/> is <see cref="FirestoreWriteOutcome.Written"/>.</param>
public sealed record FirestoreWriteResult(FirestoreWriteOutcome Outcome, string? UpdateTime);
