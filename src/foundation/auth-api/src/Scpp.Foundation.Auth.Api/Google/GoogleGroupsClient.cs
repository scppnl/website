using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.WebUtilities;
using Scpp.Foundation.Auth.Api.Serialization;

namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>
/// Finds out which of the configured Workspace security groups a user belongs to, including through nested groups, with the Cloud
/// Identity Groups API. It reads each configured group's members (<c>groups:lookup</c>, <c>groups.get</c>, <c>memberships.list</c>),
/// which every Workspace edition allows, unlike <c>searchTransitiveGroups</c>. Answers it cannot trust are failures, never "no groups".
/// </summary>
internal sealed class GoogleGroupsClient(IHttpClientFactory clients, MetadataTokenSource tokens)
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

    /// <summary>
    /// The lower-case addresses of the configured groups the user is a member of. A configured group that does not exist, or that is not
    /// a security group, never contains anyone: only the configured group itself needs the Security label.
    /// </summary>
    internal async Task<IReadOnlySet<string>> GetSecurityGroupsAsync(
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

    private async Task<bool> IsMemberOfConfiguredGroupAsync(string address, GroupWalk walk, CancellationToken cancellationToken)
    {
        var name = await LookupAsync(address, walk, cancellationToken);
        if (name is null || !await IsSecurityGroupAsync(name, walk, cancellationToken)) {
            return false;
        }

        walk.Begin(name);
        while (walk.Pending.TryDequeue(out var group)) {
            if (++walk.GroupsWalked > MaxGroupsWalked) {
                throw new GoogleUnavailableException(GoogleFailureCategory.InvalidResponse, GoogleOperation.MembershipsList);
            }

            if (await ScanGroupAsync(group.Name, group.Depth, walk, cancellationToken)) {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads the members of one group, page by page. Returns true on the user; queues the nested groups it has not seen.</summary>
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

        throw new GoogleUnavailableException(GoogleFailureCategory.InvalidResponse, GoogleOperation.MembershipsList);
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

    /// <summary>The resource name of a nested group that still has to be read, or null for one that is unknown or already seen.</summary>
    private async Task<string?> NestedGroupAsync(string address, int depth, GroupWalk walk, CancellationToken cancellationToken)
    {
        if (depth + 1 > MaxDepth) {
            throw new GoogleUnavailableException(GoogleFailureCategory.InvalidResponse, GoogleOperation.MembershipsList);
        }

        var name = await LookupAsync(address, walk, cancellationToken);
        return name is not null && walk.Visited.Add(name) ? name : null;
    }

    /// <summary>The resource name (<c>groups/…</c>) of the group with this address; null when there is no such group.</summary>
    private async Task<string?> LookupAsync(string address, GroupWalk walk, CancellationToken cancellationToken)
    {
        var url = QueryHelpers.AddQueryString(GoogleEndpoints.GroupsLookup, "groupKey.id", address);
        var response = await GetAsync(GoogleOperation.GroupsLookup, url, walk, AuthJsonContext.Default.GroupLookupResponse, cancellationToken);
        return response is null ? null : ValidName(response.Name, GoogleOperation.GroupsLookup);
    }

    private async Task<bool> IsSecurityGroupAsync(string name, GroupWalk walk, CancellationToken cancellationToken)
    {
        var group = await GetAsync(
            GoogleOperation.GroupsGet, $"{GoogleEndpoints.CloudIdentityBase}/{name}", walk, AuthJsonContext.Default.GroupResponse, cancellationToken);
        return group?.Labels?.ContainsKey(GoogleEndpoints.SecurityGroupLabel) == true;
    }

    private Task<MembershipsPage?> ListMembersAsync(string name, string? pageToken, GroupWalk walk, CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string?> { ["view"] = "FULL", ["pageSize"] = "200", ["pageToken"] = pageToken };
        var url = QueryHelpers.AddQueryString($"{GoogleEndpoints.CloudIdentityBase}/{name}/memberships", parameters);
        return GetAsync(GoogleOperation.MembershipsList, url, walk, AuthJsonContext.Default.MembershipsPage, cancellationToken);
    }

    /// <summary>A resource name is put in a URL path, so only the shape Google uses is accepted.</summary>
    private static string ValidName(string? name, GoogleOperation operation)
    {
        if (name is { Length: > NamePrefixLength } && name.StartsWith(NamePrefix, StringComparison.Ordinal) &&
            name.AsSpan(NamePrefixLength).IndexOfAnyExcept(ResourceIdCharacters) < 0) {
            return name;
        }

        throw new GoogleUnavailableException(GoogleFailureCategory.InvalidResponse, operation);
    }

    /// <summary>Calls the Cloud Identity API. Returns null for a 404, which means the group is not there.</summary>
    private async Task<T?> GetAsync<T>(
        GoogleOperation operation, string url, GroupWalk walk, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
        where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", walk.AccessToken);

        try {
            using var client = clients.CreateClient(GoogleEndpoints.CloudClient);
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) {
                return null;
            }

            if (!response.IsSuccessStatusCode) {
                throw new GoogleUnavailableException(
                    operation, (int)response.StatusCode, await ReadErrorStatusAsync(response, cancellationToken));
            }

            return await response.Content.ReadFromJsonAsync(typeInfo, cancellationToken)
                ?? throw new GoogleUnavailableException(GoogleFailureCategory.InvalidResponse, operation);
        } catch (HttpRequestException exception) {
            throw new GoogleUnavailableException(GoogleFailureCategory.Network, operation, exception);
        } catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            throw new GoogleUnavailableException(GoogleFailureCategory.Timeout, operation, exception);
        } catch (JsonException exception) {
            throw new GoogleUnavailableException(GoogleFailureCategory.InvalidResponse, operation, exception);
        }
    }

    /// <summary>
    /// Google's status word of an error answer, such as <c>PERMISSION_DENIED</c>, for the log. Anything that is not a plain upper-case
    /// word is dropped, so the log never carries text from the body.
    /// </summary>
    private static async Task<string?> ReadErrorStatusAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try {
            var body = await response.Content.ReadFromJsonAsync(AuthJsonContext.Default.GoogleErrorResponse, cancellationToken);
            var status = body?.Error?.Status;
            return status is { Length: > 0 and <= 40 } && status.All(character => char.IsAsciiLetterUpper(character) || character == '_')
                ? status
                : null;
        } catch (Exception exception) when (exception is JsonException or NotSupportedException or HttpRequestException or IOException) {
            return null;
        }
    }
}
