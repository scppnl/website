namespace Scpp.Shared.Firestore;

/// <summary>What a document must be like for a write of a commit to apply. A write that misses it fails the whole commit.</summary>
public sealed record FirestorePrecondition
{
    private FirestorePrecondition()
    {
    }

    /// <summary>The document must not exist yet (<c>currentDocument.exists=false</c>).</summary>
    public static FirestorePrecondition MustNotExist { get; } = new() { Exists = false };

    /// <summary>The document must still be the version that was read (<c>currentDocument.updateTime</c>).</summary>
    public static FirestorePrecondition IsVersion(string updateTime) => new() { UpdateTime = updateTime };

    internal bool? Exists { get; private init; }

    internal string? UpdateTime { get; private init; }
}
