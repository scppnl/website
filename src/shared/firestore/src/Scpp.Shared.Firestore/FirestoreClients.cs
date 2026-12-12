namespace Scpp.Shared.Firestore;

/// <summary>The names of the HTTP clients the library uses, so tests can replace Google's servers.</summary>
public static class FirestoreClients
{
    /// <summary>The Firestore REST API.</summary>
    public const string Rest = "firestore";

    /// <summary>Cloud Run's metadata server, which issues the access tokens.</summary>
    public const string Metadata = "firestore-metadata";
}
