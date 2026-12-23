using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.WebUtilities;

namespace Scpp.Shared.GoogleGroups;

/// <summary>
/// It reads each configured group's members (<c>groups:lookup</c>, <c>groups.get</c>, <c>memberships.list</c>), which every
/// Workspace edition allows, unlike <c>searchTransitiveGroups</c>. Answers it cannot trust are failures, never "no groups".
/// </summary>
public sealed class GoogleGroupsClient
{
    // Safety limits: a directory this large or deep is a misconfiguration, and the lookup fails closed.
    private const int MaxPagesPerGroup = 10;
    private const int MaxGroupsWalked = 25;
    private const int MaxDepth = 5;
    private const string UserType = "USER";
    private const string GroupType = "GROUP";
    private const string NamePrefix = "groups/";
    private const int NamePrefixLength = 7;
    private static readonly SearchValues<char> ResourceIdCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_");

    private readonly IHttpClientFactory clients;
    private readonly MetadataTokenSource tokens;

    internal GoogleGroupsClient(IHttpClientFactory clients, MetadataTokenSource tokens)
    {
        this.clients = clients;
        this.tokens = tokens;
    }

    /// <summary>A configured group that does not exist, or that is not a security group, never contains anyone: only the configured group itself needs the Security label.</summary>
    /// <exception cref="GoogleGroupsException">The groups could not be determined.</exception>
    public async Task<IReadOnlySet<string>> GetSecurityGroupsAsync(
        string email, IReadOnlySet<string> configuredGroups, CancellationToken cancellationToken)
    {
        var memberOf = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (configuredGroups.Count == 0) {
            return memberOf;
        }

        var walk = new GroupWalk(email, await tokens.GetAsync(cancellationToken));
        foreach (var address in configuredGroups) {
            if (await IsMemberOfConfiguredGroupAsync(address, walk, cancellationToken)) {
                memberOf.Add(address.ToLowerInvariant());
            }
        }

        return memberOf;
    }

    /// <summary>The rules of <see cref="GetSecurityGroupsAsync"/>, stopping at the first group that contains the address.</summary>
    /// <exception cref="GoogleGroupsException">The groups could not be determined.</exception>
    public async Task<bool> IsMemberOfAnyAsync(string email, IReadOnlyCollection<string> groups, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(groups);
        if (groups.Count == 0) {
            return false;
        }

        var walk = new GroupWalk(email, await tokens.GetAsync(cancellationToken));
        foreach (var address in groups) {
            if (await IsMemberOfConfiguredGroupAsync(address, walk, cancellationToken)) {
                return true;
            }
        }

        return false;
    }

    /// <summary>Says why a group can or cannot grant anything, without reading its members.</summary>
    /// <exception cref="GoogleGroupsException">Google could not say; a <c>403</c> to the group calls is an answer, not a failure.</exception>
    public async Task<GoogleGroupStatus> GetStatusAsync(string address, CancellationToken cancellationToken)
    {
        var walk = new GroupWalk(address, await tokens.GetAsync(cancellationToken));
        try {
            if (await LookupAsync(address, walk, cancellationToken) is not { } name ||
                await GetGroupAsync(name, walk, cancellationToken) is not { } group) {
                return GoogleGroupStatus.NotFound;
            }

            return HasSecurityLabel(group) ? GoogleGroupStatus.Usable : GoogleGroupStatus.NoSecurityLabel;
        } catch (GoogleGroupsException exception) when (exception.StatusCode == (int)HttpStatusCode.Forbidden) {
            return GoogleGroupStatus.NotReadable;
        }
    }

    private async Task<bool> IsMemberOfConfiguredGroupAsync(string address, GroupWalk walk, CancellationToken cancellationToken)
    {
        var name = await LookupAsync(address, walk, cancellationToken);
        if (name is null || !await IsSecurityGroupAsync(name, walk, cancellationToken)) {
            return false;
        }

        walk.Begin(name);
        while (walk.Pending.TryDequeue(out var group)) {
            if (++walk.GroupsWalked > MaxGroupsWalked) {
                throw new GoogleGroupsException(GoogleGroupsFailureCategory.InvalidResponse, GoogleGroupsOperation.MembershipsList);
            }

            if (await ScanGroupAsync(group.Name, group.Depth, walk, cancellationToken)) {
                return true;
            }
        }

        return false;
    }

    private async Task<bool> ScanGroupAsync(string groupName, int depth, GroupWalk walk, CancellationToken cancellationToken)
    {
        string? pageToken = null;
        for (var page = 0; page < MaxPagesPerGroup; page++) {
            var members = await ListMembersAsync(groupName, pageToken, walk, cancellationToken);
            if (await ScanPageAsync(members?.Memberships ?? [], depth, walk, cancellationToken)) {
                return true;
            }

            pageToken = members?.NextPageToken;
            if (string.IsNullOrEmpty(pageToken)) {
                return false;
            }
        }

        throw new GoogleGroupsException(GoogleGroupsFailureCategory.InvalidResponse, GoogleGroupsOperation.MembershipsList);
    }

    private async Task<bool> ScanPageAsync(List<GroupMember> members, int depth, GroupWalk walk, CancellationToken cancellationToken)
    {
        foreach (var member in members) {
            var id = member.PreferredMemberKey?.Id;
            if (string.IsNullOrEmpty(id)) {
                continue;
            }

            if (member.Type == UserType && string.Equals(id, walk.Email, StringComparison.OrdinalIgnoreCase)) {
                return true;
            }

            if (member.Type == GroupType && await NestedGroupAsync(id, depth, walk, cancellationToken) is { } nested) {
                walk.Pending.Enqueue((nested, depth + 1));
            }
        }

        return false;
    }

    private async Task<string?> NestedGroupAsync(string address, int depth, GroupWalk walk, CancellationToken cancellationToken)
    {
        if (depth + 1 > MaxDepth) {
            throw new GoogleGroupsException(GoogleGroupsFailureCategory.InvalidResponse, GoogleGroupsOperation.MembershipsList);
        }

        var name = await LookupAsync(address, walk, cancellationToken);
        return name is not null && walk.Visited.Add(name) ? name : null;
    }

    private async Task<string?> LookupAsync(string address, GroupWalk walk, CancellationToken cancellationToken)
    {
        var url = QueryHelpers.AddQueryString(GoogleGroupsEndpoints.GroupsLookup, "groupKey.id", address);
        var response = await GetAsync(GoogleGroupsOperation.GroupsLookup, url, walk, GoogleGroupsJsonContext.Default.GroupLookupResponse, cancellationToken);
        return response is null ? null : ValidName(response.Name, GoogleGroupsOperation.GroupsLookup);
    }

    private async Task<bool> IsSecurityGroupAsync(string name, GroupWalk walk, CancellationToken cancellationToken) =>
        await GetGroupAsync(name, walk, cancellationToken) is { } group && HasSecurityLabel(group);

    private Task<GroupResponse?> GetGroupAsync(string name, GroupWalk walk, CancellationToken cancellationToken) =>
        GetAsync(GoogleGroupsOperation.GroupsGet, $"{GoogleGroupsEndpoints.CloudIdentityBase}/{name}", walk,
            GoogleGroupsJsonContext.Default.GroupResponse, cancellationToken);

    private static bool HasSecurityLabel(GroupResponse group) => group.Labels?.ContainsKey(GoogleGroupsEndpoints.SecurityGroupLabel) == true;

    private Task<MembershipsPage?> ListMembersAsync(string name, string? pageToken, GroupWalk walk, CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string?> { ["view"] = "FULL", ["pageSize"] = "200", ["pageToken"] = pageToken };
        var url = QueryHelpers.AddQueryString($"{GoogleGroupsEndpoints.CloudIdentityBase}/{name}/memberships", parameters);
        return GetAsync(GoogleGroupsOperation.MembershipsList, url, walk, GoogleGroupsJsonContext.Default.MembershipsPage, cancellationToken);
    }

    /// <summary>A resource name is put in a URL path, so only the shape Google uses is accepted.</summary>
    private static string ValidName(string? name, GoogleGroupsOperation operation)
    {
        if (name is { Length: > NamePrefixLength } && name.StartsWith(NamePrefix, StringComparison.Ordinal) &&
            name.AsSpan(NamePrefixLength).IndexOfAnyExcept(ResourceIdCharacters) < 0) {
            return name;
        }

        throw new GoogleGroupsException(GoogleGroupsFailureCategory.InvalidResponse, operation);
    }

    private async Task<T?> GetAsync<T>(
        GoogleGroupsOperation operation, string url, GroupWalk walk, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
        where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", walk.AccessToken);

        try {
            using var client = clients.CreateClient(GoogleGroupsClients.Cloud);
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) {
                return null;
            }

            if (!response.IsSuccessStatusCode) {
                throw new GoogleGroupsException(
                    operation, (int)response.StatusCode, await ReadErrorStatusAsync(response, cancellationToken));
            }

            return await response.Content.ReadFromJsonAsync(typeInfo, cancellationToken)
                ?? throw new GoogleGroupsException(GoogleGroupsFailureCategory.InvalidResponse, operation);
        } catch (HttpRequestException exception) {
            throw new GoogleGroupsException(GoogleGroupsFailureCategory.Network, operation, exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            throw new GoogleGroupsException(GoogleGroupsFailureCategory.Timeout, operation, exception);
        } catch (JsonException exception) {
            throw new GoogleGroupsException(GoogleGroupsFailureCategory.InvalidResponse, operation, exception);
        }
    }

    /// <summary>Anything that is not a plain upper-case word is dropped, so the log never carries text from the body.</summary>
    private static async Task<string?> ReadErrorStatusAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try {
            var body = await response.Content.ReadFromJsonAsync(GoogleGroupsJsonContext.Default.GoogleErrorResponse, cancellationToken);
            var status = body?.Error?.Status;
            return status is { Length: > 0 and <= 40 } && status.All(character => char.IsAsciiLetterUpper(character) || character == '_')
                ? status
                : null;
        } catch (Exception exception) when (exception is JsonException or NotSupportedException or HttpRequestException or IOException) {
            return null;
        }
    }
}
