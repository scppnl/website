namespace Scpp.Shared.GoogleGroups;

/// <summary>The named HTTP client, so a test can replace its handler.</summary>
public static class GoogleGroupsClients
{
    /// <summary>Calls both the metadata server, for the access token, and the Cloud Identity API.</summary>
    public const string Cloud = "google-cloud";
}
