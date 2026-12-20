namespace Scpp.Shared.Firestore;

public sealed record FirestoreWrite
{
    private FirestoreWrite(string collection, string id, FirestorePrecondition precondition)
    {
        Collection = collection;
        Id = id;
        Precondition = precondition;
    }

    public string Collection { get; }

    public string Id { get; }

    public FirestorePrecondition Precondition { get; }

    internal HttpContent? Fields { get; private init; }

    internal IReadOnlyList<string> FieldPaths { get; private init; } = [];

    public static FirestoreWrite Create(string collection, string id, HttpContent fields) =>
        new(collection, id, FirestorePrecondition.MustNotExist) { Fields = fields };

    public static FirestoreWrite Update(string collection, string id, FirestoreUpdate update) =>
        new(collection, id, FirestorePrecondition.IsVersion(update.UpdateTime)) { Fields = update.Fields, FieldPaths = update.FieldPaths };

    public static FirestoreWrite Delete(string collection, string id, string updateTime) =>
        new(collection, id, FirestorePrecondition.IsVersion(updateTime));
}
