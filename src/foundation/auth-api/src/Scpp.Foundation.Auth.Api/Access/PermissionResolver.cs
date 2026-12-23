using Scpp.Foundation.Auth.Api.Configuration;
using Scpp.Foundation.Auth.Api.Google;
using Scpp.Shared.GoogleGroups;

namespace Scpp.Foundation.Auth.Api.Access;

/// <exception cref="GoogleUnavailableException">
/// Both methods throw it when the groups could not be determined; callers must not grant anything then.
/// </exception>
internal sealed class PermissionResolver(AuthSettings settings, GroupMembershipCache cache, GoogleGroupsClient groups)
{
    private readonly IReadOnlySet<string> configuredGroups =
        settings.Permissions.SelectMany(rule => rule.Groups).ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal async Task<IReadOnlyList<string>> ResolveAsync(string email, CancellationToken cancellationToken)
    {
        if (settings.Permissions.Count == 0) {
            return [];
        }

        return cache.TryGet(email, out var memberOf)
            ? Map(memberOf)
            : await RefreshAsync(email, cancellationToken);
    }

    /// <summary>Always asks Google, so a new session starts from the current memberships.</summary>
    internal async Task<IReadOnlyList<string>> RefreshAsync(string email, CancellationToken cancellationToken)
    {
        if (settings.Permissions.Count == 0) {
            return [];
        }

        var memberOf = await LookUpAsync(email, cancellationToken);
        cache.Set(email, memberOf);
        return Map(memberOf);
    }

    private async Task<IReadOnlySet<string>> LookUpAsync(string email, CancellationToken cancellationToken)
    {
        try {
            return await groups.GetSecurityGroupsAsync(email, configuredGroups, cancellationToken);
        } catch (GoogleGroupsException exception) {
            throw GoogleUnavailableException.From(exception);
        }
    }

    private string[] Map(IReadOnlySet<string> memberOf) =>
        settings.Permissions
            .Where(rule => rule.Groups.Overlaps(memberOf))
            .Select(rule => rule.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
}
