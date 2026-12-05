namespace Scpp.Foundation.Access.Api.Google;

internal static class GoogleEndpoints
{
    /// <summary>The named HTTP client for the metadata server and Firestore, so tests can replace Google.</summary>
    internal const string CloudClient = "google-cloud";

    /// <summary>Cloud Run's metadata server, which issues access tokens for the service's own service account.</summary>
    internal const string MetadataToken = "http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/token";

    /// <summary>The only scope the service account asks for: reading and writing Firestore documents.</summary>
    internal const string DatastoreScope = "https://www.googleapis.com/auth/datastore";
}
