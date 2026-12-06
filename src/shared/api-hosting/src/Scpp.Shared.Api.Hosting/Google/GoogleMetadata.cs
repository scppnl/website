namespace Scpp.Shared.Api.Hosting.Google;

internal static class GoogleMetadata
{
    /// <summary>Cloud Run's metadata server, which issues access tokens for the service's own service account.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S1075:URIs should not be hardcoded",
        Justification = "The metadata server has one fixed address on Google Cloud; it is not deployment configuration.")]
    internal const string TokenUrl = "http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/token";

    internal const string Host = "metadata.google.internal";
}
