using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.WebUtilities;

namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

/// <summary>Stands in for Google's discovery document, JWKS and token endpoint. Nothing leaves the process.</summary>
internal sealed class GoogleHttpStub : HttpMessageHandler
{
    internal ConcurrentQueue<Dictionary<string, string>> TokenRequests { get; } = new();
    internal string IdToken { get; set; } = "";
    internal HttpStatusCode TokenStatus { get; set; } = HttpStatusCode.OK;
    internal string? TokenBody { get; set; }
    internal Exception? TokenFailure { get; set; }
    internal HttpStatusCode DiscoveryStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Requests to the metadata server's token endpoint.</summary>
    internal ConcurrentQueue<RecordedRequest> MetadataRequests { get; } = new();
    internal HttpStatusCode MetadataStatus { get; set; } = HttpStatusCode.OK;
    internal int MetadataExpiresIn { get; set; } = 3600;

    /// <summary>Requests to the Cloud Identity API: <c>groups:lookup</c>, <c>groups.get</c> and <c>memberships.list</c>.</summary>
    internal ConcurrentQueue<CloudIdentityRequest> GroupRequests { get; } = new();

    /// <summary>The status every Cloud Identity call answers with, unless <see cref="CallStatuses"/> names one for the call.</summary>
    internal HttpStatusCode GroupsStatus { get; set; } = HttpStatusCode.OK;

    internal Dictionary<CloudIdentityCall, HttpStatusCode> CallStatuses { get; } = [];
    internal Exception? GroupsFailure { get; set; }

    /// <summary>Replaces the resource name that <c>groups:lookup</c> answers with.</summary>
    internal string? LookupNameOverride { get; set; }

    /// <summary>The email of the user who signed in last; the user that <see cref="Groups"/> puts into groups.</summary>
    internal string SignedInEmail { get; set; } = "member@scpp.nl";

    /// <summary>Security groups, by address, that have the signed-in user as a direct member.</summary>
    internal IReadOnlyList<string> Groups { get; set; } = [];

    /// <summary>Other groups of the directory, by address, next to the ones <see cref="Groups"/> describes.</summary>
    internal Dictionary<string, StubGroup> Directory { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How many members one page holds; 0 puts everything on one page.</summary>
    internal int GroupsPageSize { get; set; }

    /// <summary>How many times the API looked up the given group, which is once for every refresh of the memberships.</summary>
    internal int LookupsOf(string address) =>
        GroupRequests.Count(request => request.Call == CloudIdentityCall.Lookup && string.Equals(request.Target, address, StringComparison.OrdinalIgnoreCase));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        if (uri is { Host: "oauth2.googleapis.com", AbsolutePath: "/token" }) {
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
            TokenRequests.Enqueue(form.ToDictionary(pair => pair.Key, pair => pair.Value.ToString()));
            return TokenFailure is not null
                ? throw TokenFailure
                : Json(TokenStatus, TokenBody ?? $"{{\"access_token\":\"unused\",\"token_type\":\"Bearer\",\"id_token\":\"{IdToken}\"}}");
        }

        if (uri is { Host: "metadata.google.internal", AbsolutePath: "/computeMetadata/v1/instance/service-accounts/default/token" }) {
            MetadataRequests.Enqueue(Record(request));
            return Json(MetadataStatus, $"{{\"access_token\":\"test-access-token\",\"expires_in\":{MetadataExpiresIn},\"token_type\":\"Bearer\"}}");
        }

        if (uri.Host == "cloudidentity.googleapis.com") {
            return CloudIdentity(request);
        }

        if (uri is { Host: "accounts.google.com", AbsolutePath: "/.well-known/openid-configuration" }) {
            return Json(DiscoveryStatus, "{\"issuer\":\"https://accounts.google.com\"," +
                "\"authorization_endpoint\":\"https://accounts.google.com/o/oauth2/v2/auth\"," +
                "\"token_endpoint\":\"https://oauth2.googleapis.com/token\"," +
                "\"jwks_uri\":\"https://www.googleapis.com/oauth2/v3/certs\"," +
                "\"response_types_supported\":[\"code\"],\"subject_types_supported\":[\"public\"]," +
                "\"id_token_signing_alg_values_supported\":[\"RS256\"]}");
        }

        return uri is { Host: "www.googleapis.com", AbsolutePath: "/oauth2/v3/certs" }
            ? Json(HttpStatusCode.OK, $"{{\"keys\":[{TestSigningKey.Primary.Jwk}]}}")
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static RecordedRequest Record(HttpRequestMessage request)
    {
        var query = QueryHelpers.ParseQuery(request.RequestUri!.Query);
        return new(
            query.TryGetValue("scopes", out var scopes) ? scopes.ToString() : null,
            request.Headers.TryGetValues("Metadata-Flavor", out var flavor) ? flavor.Single() : null);
    }

    private HttpResponseMessage CloudIdentity(HttpRequestMessage request)
    {
        var uri = request.RequestUri!;
        var query = QueryHelpers.ParseQuery(uri.Query);
        var pageToken = query.TryGetValue("pageToken", out var token) ? token.ToString() : null;
        var path = uri.AbsolutePath;
        var (call, target) = path switch
        {
            "/v1/groups:lookup" => (CloudIdentityCall.Lookup, query["groupKey.id"].ToString()),
            _ when path.EndsWith("/memberships", StringComparison.Ordinal) => (CloudIdentityCall.List, path["/v1/".Length..^"/memberships".Length]),
            _ => (CloudIdentityCall.Get, path["/v1/".Length..]),
        };
        GroupRequests.Enqueue(new(call, target, pageToken, request.Headers.Authorization?.ToString(), uri.PathAndQuery));
        if (GroupsFailure is not null) {
            throw GroupsFailure;
        }

        var status = CallStatuses.TryGetValue(call, out var forced) ? forced : GroupsStatus;
        if (status != HttpStatusCode.OK) {
            return Json(status, ErrorBody(status));
        }

        var directory = EffectiveDirectory();
        return call switch
        {
            CloudIdentityCall.Lookup => directory.ContainsKey(target)
                ? Json(HttpStatusCode.OK, $"{{\"name\":\"{LookupNameOverride ?? ResourceName(target)}\"}}")
                : new HttpResponseMessage(HttpStatusCode.NotFound),
            _ => Find(directory, target) is { } group
                ? Json(HttpStatusCode.OK, call == CloudIdentityCall.Get ? GroupBody(target, group) : MembersPage(group, pageToken))
                : new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    /// <summary>The explicit directory, plus a security group for every address in <see cref="Groups"/> that has the signed-in user as a member.</summary>
    private Dictionary<string, StubGroup> EffectiveDirectory()
    {
        var directory = new Dictionary<string, StubGroup>(Directory, StringComparer.OrdinalIgnoreCase);
        foreach (var address in Groups) {
            directory.TryAdd(address, new(true, [StubMember.User(SignedInEmail)]));
        }

        return directory;
    }

    private static StubGroup? Find(Dictionary<string, StubGroup> directory, string resourceName) =>
        directory.FirstOrDefault(pair => ResourceName(pair.Key) == resourceName).Value;

    /// <summary>The Google-style resource name of a group; only letters, digits and hyphens, like the real ones.</summary>
    private static string ResourceName(string address) =>
        "groups/" + address.ToLowerInvariant().Replace('@', '-').Replace('.', '-');

    private static string GroupBody(string name, StubGroup group) =>
        "{\"name\":\"" + name + "\",\"labels\":{\"cloudidentity.googleapis.com/groups.discussion_forum\":\"\"" +
        (group.Security ? ",\"cloudidentity.googleapis.com/groups.security\":\"\"" : "") + "}}";

    /// <summary>The page the given token asks for. A token is the index of the first member on that page.</summary>
    private string MembersPage(StubGroup group, string? pageToken)
    {
        var start = pageToken is null ? 0 : int.Parse(pageToken, System.Globalization.CultureInfo.InvariantCulture);
        var size = GroupsPageSize == 0 ? group.Members.Count : GroupsPageSize;
        var page = group.Members.Skip(start).Take(size)
            .Select(member => $"{{\"preferredMemberKey\":{{\"id\":\"{System.Text.Json.JsonEncodedText.Encode(member.Id)}\"}},\"type\":\"{member.Type}\"}}");
        var next = start + size < group.Members.Count ? $",\"nextPageToken\":\"{start + size}\"" : "";
        return $"{{\"memberships\":[{string.Join(',', page)}]{next}}}";
    }

    private static string ErrorBody(HttpStatusCode status)
    {
        var word = status switch
        {
            HttpStatusCode.Forbidden => "PERMISSION_DENIED",
            HttpStatusCode.TooManyRequests => "RESOURCE_EXHAUSTED",
            _ => "INTERNAL",
        };
        return $"{{\"error\":{{\"code\":{(int)status},\"message\":\"private text that is never logged\",\"status\":\"{word}\"}}}}";
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
}
