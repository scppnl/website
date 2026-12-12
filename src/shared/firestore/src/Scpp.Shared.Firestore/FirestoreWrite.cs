namespace Scpp.Shared.Firestore;

/// <summary>One write of a <see cref="FirestoreClient.CommitAsync(IReadOnlyList{FirestoreWrite}, CancellationToken)"/>: a new document, a change to named fields, or a delete.</summary>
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

    /// <summary>The body of a create or an update, for example from <see cref="FirestoreContent.Fields"/>; null for a delete.</summary>
    internal HttpContent? Fields { get; private init; }

    /// <summary>The fields an update writes; empty for a create (every field) and a delete.</summary>
    internal IReadOnlyList<string> FieldPaths { get; private init; } = [];

    /// <summary>A new document, which must not exist yet.</summary>
    public static FirestoreWrite Create(string collection, string id, HttpContent fields) =>
        new(collection, id, FirestorePrecondition.MustNotExist) { Fields = fields };

    /// <summary>A change to the fields the update names, if the document is still the version that was read.</summary>
    public static FirestoreWrite Update(string collection, string id, FirestoreUpdate update) =>
        new(collection, id, FirestorePrecondition.IsVersion(update.UpdateTime)) { Fields = update.Fields, FieldPaths = update.FieldPaths };

    /// <summary>Deletes the document, if it is still the version that was read.</summary>
    public static FirestoreWrite Delete(string collection, string id, string updateTime) =>
        new(collection, id, FirestorePrecondition.IsVersion(updateTime));
}
