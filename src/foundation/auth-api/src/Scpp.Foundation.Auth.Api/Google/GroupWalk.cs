namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>
/// The user and access token for a group lookup, plus the traversal state for the current configured group.
/// </summary>
internal sealed class GroupWalk(string email, string accessToken)
{
    internal string Email { get; } = email;

    internal string AccessToken { get; } = accessToken;

    internal int GroupsWalked { get; set; }

    /// <summary>Groups already queued for the configured group being read; stops loops in nested groups.</summary>
    internal HashSet<string> Visited { get; } = new(StringComparer.Ordinal);

    internal Queue<(string Name, int Depth)> Pending { get; } = new();

    /// <summary>Starts a configured group with a fresh traversal count, visited set, and queue.</summary>
    internal void Begin(string groupName)
    {
        GroupsWalked = 0;
        Visited.Clear();
        Pending.Clear();
        Visited.Add(groupName);
        Pending.Enqueue((groupName, 0));
    }
}
