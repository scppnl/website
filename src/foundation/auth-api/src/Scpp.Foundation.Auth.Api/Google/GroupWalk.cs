namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>
/// What one group lookup carries along: whose groups are searched, the access token, how many groups it has read so far, and, for the
/// configured group being read, the nested groups seen and still to read.
/// </summary>
internal sealed class GroupWalk(string email, string accessToken)
{
    internal string Email { get; } = email;

    internal string AccessToken { get; } = accessToken;

    internal int GroupsWalked { get; set; }

    /// <summary>Groups already queued for the configured group being read; stops loops in nested groups.</summary>
    internal HashSet<string> Visited { get; } = new(StringComparer.Ordinal);

    internal Queue<(string Name, int Depth)> Pending { get; } = new();

    /// <summary>Starts reading a configured group: forgets the groups of the previous one.</summary>
    internal void Begin(string groupName)
    {
        Visited.Clear();
        Pending.Clear();
        Visited.Add(groupName);
        Pending.Enqueue((groupName, 0));
    }
}
