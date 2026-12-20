namespace Scpp.Foundation.Auth.Api.Google;

internal sealed class GroupWalk(string email, string accessToken)
{
    internal string Email { get; } = email;

    internal string AccessToken { get; } = accessToken;

    internal int GroupsWalked { get; set; }

    /// <summary>Stops loops in nested groups.</summary>
    internal HashSet<string> Visited { get; } = new(StringComparer.Ordinal);

    internal Queue<(string Name, int Depth)> Pending { get; } = new();

    internal void Begin(string groupName)
    {
        GroupsWalked = 0;
        Visited.Clear();
        Pending.Clear();
        Visited.Add(groupName);
        Pending.Enqueue((groupName, 0));
    }
}
