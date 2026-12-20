namespace Scpp.Shared.Firestore;

/// <summary>Named so that tests can replace Google's servers.</summary>
public static class FirestoreClients
{
    public const string Rest = "firestore";

    public const string Metadata = "firestore-metadata";
}
