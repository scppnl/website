namespace Scpp.Shared.Api.Hosting.Google;

internal static class GoogleMetadata
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S1075:URIs should not be hardcoded",
        Justification = "The metadata server has one fixed address on Google Cloud; it is not deployment configuration.")]
    internal const string TokenUrl = "http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/token";

    internal const string Host = "metadata.google.internal";
}
