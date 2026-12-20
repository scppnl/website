namespace Scpp.Shared.Firestore;

public sealed record FirestoreUpdate(string UpdateTime, IReadOnlyList<string> FieldPaths, HttpContent Fields);
