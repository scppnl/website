using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>The metadata server and the Cloud Identity calls the group library makes.</summary>
internal sealed class GroupsStub : HttpMessageHandler
{
    private const string Prefix = "/v1/";
    private const string Members = "/memberships";

    private readonly ConcurrentDictionary<string, StubGroup> groups = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One line per call to Cloud Identity, such as <c>lookup leiding@scpp.nl</c>.</summary>
    internal ConcurrentQueue<string> Calls { get; } = new();

    internal int TokenRequests { get; private set; }

    internal HttpStatusCode? Status { get; set; }

    internal HttpStatusCode? GetStatus { get; set; }

    internal Exception? Failure { get; set; }

    internal Func<CancellationToken, Task>? BeforeAnswerAsync { get; set; }

    internal void Add(string address, params string[] members) => groups[address] = new(true, members);

    internal void AddWithoutSecurityLabel(string address, params string[] members) => groups[address] = new(false, members);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        if (uri.Host == "metadata.google.internal") {
            TokenRequests++;
            return Answer(HttpStatusCode.OK, """{"access_token":"groups-token","expires_in":3600}""");
        }

        var (call, target) = uri.AbsolutePath switch
        {
            "/v1/groups:lookup" => ("lookup", QueryHelpers.ParseQuery(uri.Query)["groupKey.id"].ToString()),
            var path when path.EndsWith(Members, StringComparison.Ordinal) => ("list", AddressOf(path[Prefix.Length..^Members.Length])),
            var path => ("get", AddressOf(path[Prefix.Length..])),
        };
        Calls.Enqueue($"{call} {target}");
        if (BeforeAnswerAsync is { } before) {
            await before(cancellationToken);
        }

        if (Failure is not null) {
            throw Failure;
        }

        if (Status is { } status) {
            return Answer(status, """{"error":{"status":"UNAVAILABLE","message":"private text"}}""");
        }

        if (call == "get" && GetStatus is { } getStatus) {
            return Answer(getStatus, """{"error":{"status":"PERMISSION_DENIED","message":"private text"}}""");
        }

        return groups.TryGetValue(target, out var group)
            ? Answer(HttpStatusCode.OK, Body(call, target, group))
            : Answer(HttpStatusCode.NotFound, "{}");
    }

    private static string Body(string call, string address, StubGroup group) => call switch
    {
        "lookup" => $$"""{"name":"groups/{{Convert.ToHexString(Encoding.UTF8.GetBytes(address.ToLowerInvariant()))}}"}""",
        "get" => group.Security ? """{"labels":{"cloudidentity.googleapis.com/groups.security":""} }""" : """{"labels":{}}""",
        _ => "{\"memberships\":[" + string.Join(',', group.Members.Select(member =>
            $$"""{"preferredMemberKey":{"id":"{{member}}"},"type":"USER"}""")) + "]}",
    };

    private static string AddressOf(string name) => Encoding.UTF8.GetString(Convert.FromHexString(name["groups/".Length..]));

    private static HttpResponseMessage Answer(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
