namespace Scpp.Foundation.Auth.Api.Google;

internal static class GoogleEndpoints
{
    internal const string Authorization = "https://accounts.google.com/o/oauth2/v2/auth";
    internal const string Token = "https://oauth2.googleapis.com/token";
    internal const string Discovery = "https://accounts.google.com/.well-known/openid-configuration";
    internal const string MetadataClient = "google-oidc-metadata";

    internal const string MetadataToken = "http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/token";

    internal const string GroupsScope = "https://www.googleapis.com/auth/cloud-identity.groups.readonly";

    internal const string CloudIdentityBase = "https://cloudidentity.googleapis.com/v1";

    /// <summary>Unlike the transitive search, it works on every Workspace edition.</summary>
    internal const string GroupsLookup = CloudIdentityBase + "/groups:lookup";

    internal const string SecurityGroupLabel = "cloudidentity.googleapis.com/groups.security";

    internal const string CloudClient = "google-cloud";
}
