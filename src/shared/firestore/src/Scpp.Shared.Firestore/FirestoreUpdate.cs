namespace Scpp.Shared.Firestore;

/// <summary>A change to some fields of a document, made only if the document is still the version that was read.</summary>
/// <param name="UpdateTime">The <c>updateTime</c> of the version that was read.</param>
/// <param name="FieldPaths">The fields the update writes; nothing else changes.</param>
/// <param name="Fields">The new values, for example from <see cref="FirestoreContent.Fields"/>.</param>
public sealed record FirestoreUpdate(string UpdateTime, IReadOnlyList<string> FieldPaths, HttpContent Fields);
