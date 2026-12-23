using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Scpp.Shared.GoogleGroups.UnitTests.Testing;

/// <summary>The metadata server and the three Cloud Identity calls the library makes.</summary>
internal sealed class DirectoryStub : HttpMessageHandler
{
    internal const string SecurityLabel = "cloudidentity.googleapis.com/groups.security";

    private const string Prefix = "/v1/";
    private const string Members = "/memberships";

    private readonly Dictionary<string, StubGroup> groups = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One line per call, such as <c>lookup leiding@scpp.nl</c>.</summary>
    internal ConcurrentQueue<string> Calls { get; } = new();

    internal List<string> Scopes { get; } = [];

    internal Dictionary<string, HttpStatusCode> CallStatuses { get; } = [];

    internal HttpStatusCode MetadataStatus { get; set; } = HttpStatusCode.OK;

    internal Exception? Failure { get; set; }

    internal void Add(string address, bool security, params string[] members) => groups[address] = new(security, members);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var uri = request.RequestUri!;
        var query = QueryHelpers.ParseQuery(uri.Query);
        if (uri.Host == "metadata.google.internal") {
            Scopes.Add(query["scopes"].ToString());
            return Answer(MetadataStatus, """{"access_token":"token","expires_in":3600}""");
        }

        var (call, target) = uri.AbsolutePath switch
        {
            "/v1/groups:lookup" => ("lookup", query["groupKey.id"].ToString()),
            var path when path.EndsWith(Members, StringComparison.Ordinal) => ("list", AddressOf(path[Prefix.Length..^Members.Length])),
            var path => ("get", AddressOf(path[Prefix.Length..])),
        };
        Calls.Enqueue($"{call} {target}");
        if (Failure is not null) {
            throw Failure;
        }

        if (CallStatuses.TryGetValue(call, out var status)) {
            return Answer(status, """{"error":{"status":"PERMISSION_DENIED","message":"private text"}}""");
        }

        return groups.TryGetValue(target, out var group)
            ? Answer(HttpStatusCode.OK, Body(call, target, group))
            : Answer(HttpStatusCode.NotFound, "{}");
    }

    private static string Body(string call, string address, StubGroup group) => call switch
    {
        "lookup" => $$"""{"name":"{{NameOf(address)}}"}""",
        "get" => group.Security ? $$"""{"labels":{"{{SecurityLabel}}":""} }""" : """{"labels":{}}""",
        _ => "{\"memberships\":[" + string.Join(',', group.Members.Select(Member)) + "]}",
    };

    /// <summary>A member that starts with <c>group:</c> is a nested group.</summary>
    private static string Member(string member) =>
        member.StartsWith("group:", StringComparison.Ordinal)
            ? $$"""{"preferredMemberKey":{"id":"{{member["group:".Length..]}}"},"type":"GROUP"}"""
            : $$"""{"preferredMemberKey":{"id":"{{member}}"},"type":"USER"}""";

    private static string NameOf(string address) => "groups/" + Convert.ToHexString(Encoding.UTF8.GetBytes(address.ToLowerInvariant()));

    private static string AddressOf(string name) => Encoding.UTF8.GetString(Convert.FromHexString(name["groups/".Length..]));

    private static Task<HttpResponseMessage> Answer(HttpStatusCode status, string body) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
}
