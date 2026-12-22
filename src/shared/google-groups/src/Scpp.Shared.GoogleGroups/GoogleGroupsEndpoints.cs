namespace Scpp.Shared.GoogleGroups;

internal static class GoogleGroupsEndpoints
{
    internal const string MetadataToken = "http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/token";

    internal const string GroupsScope = "https://www.googleapis.com/auth/cloud-identity.groups.readonly";

    internal const string CloudIdentityBase = "https://cloudidentity.googleapis.com/v1";

    /// <summary>Unlike the transitive search, it works on every Workspace edition.</summary>
    internal const string GroupsLookup = CloudIdentityBase + "/groups:lookup";

    internal const string SecurityGroupLabel = "cloudidentity.googleapis.com/groups.security";
}
