namespace Scpp.Shared.Firestore;

public sealed record FirestorePrecondition
{
    private FirestorePrecondition()
    {
    }

    public static FirestorePrecondition MustNotExist { get; } = new() { Exists = false };

    public static FirestorePrecondition IsVersion(string updateTime) => new() { UpdateTime = updateTime };

    internal bool? Exists { get; private init; }

    internal string? UpdateTime { get; private init; }
}
