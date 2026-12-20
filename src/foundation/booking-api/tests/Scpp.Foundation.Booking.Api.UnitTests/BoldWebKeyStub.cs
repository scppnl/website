using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>A share the stub holds, as the booking API made it.</summary>
internal sealed record BoldStubShare(long Id, string? ExternalId, long ReceiverId, long? DeviceId, long? DeviceGroupId, string? WebKey, JsonObject Body);

/// <summary>A request the stub received.</summary>
internal sealed record BoldStubCall(string Method, string Path, string Query, string? Body, string? Authorization);

/// <summary>
/// Stands in for the Bold API as far as reservation WebKeys use it: it lists, makes and deletes shares like the documented API, with
/// a WebKey link on every share made with <c>createWebKey</c>, and a 409 <c>DuplicateShareExternalId</c> for a repeated external id.
/// </summary>
internal sealed class BoldWebKeyStub : HttpMessageHandler
{
    internal const long OrganizationId = 142540;
    internal const long LargeFrontDoor = 162489;
    internal const long SmallFrontDoor = 162680;
    internal const long BothFrontDoors = 18913;
    internal const long Receiver = 1202155;
    internal const string KeyId = "test-key-id";
    internal const string Secret = "test-key-secret";
    internal const string ApiKeyJson = $$"""{"key_id":"{{KeyId}}","secret":"{{Secret}}"}""";

    private readonly object gate = new();
    private readonly List<BoldStubShare> shares = [];
    private readonly ConcurrentQueue<BoldStubCall> calls = new();
    private readonly Queue<(HttpStatusCode Status, string? Body)> createAnswers = new();
    private long nextShareId = 9000;
    private int loseNextCreateAnswers;

    internal IReadOnlyList<BoldStubCall> Calls => [.. calls];

    internal IReadOnlyList<BoldStubShare> Shares
    {
        get {
            lock (gate) {
                return [.. shares];
            }
        }
    }

    /// <summary>The host of the links made, as the production host is not documented.</summary>
    internal string LinkHost { get; set; } = "webkey-staging.boldsmartlock.com";

    /// <summary>When set, a share is made without a link.</summary>
    internal bool OmitWebKey { get; set; }

    /// <summary>When set, a list of shares leaves out the external ids.</summary>
    internal bool ListsOmitExternalIds { get; set; }

    /// <summary>When set, the connection fails, as when Bold cannot be reached.</summary>
    internal bool Unreachable { get; set; }

    /// <summary>When set, every request is answered with this status, as if Bold were down or refused the key.</summary>
    internal HttpStatusCode? Down { get; set; }

    /// <summary>When set, deleting a share is answered with this status, without deleting it.</summary>
    internal HttpStatusCode? DeleteAnswer { get; set; }

    /// <summary>How long every answer takes, as when Bold is slow.</summary>
    internal TimeSpan Latency { get; set; }

    /// <summary>A share that was made elsewhere, in the Portal for example, for the receiver.</summary>
    internal BoldStubShare AddShare(string? externalId, long receiverId = Receiver, long deviceId = LargeFrontDoor)
    {
        lock (gate) {
            var id = nextShareId++;
            var share = new BoldStubShare(id, externalId, receiverId, deviceId, null, Link(), []);
            shares.Add(share);
            return share;
        }
    }

    /// <summary>The answers of the next share creations, in order, instead of making the share.</summary>
    internal void FailCreates(params HttpStatusCode[] statuses)
    {
        lock (gate) {
            foreach (var status in statuses) {
                createAnswers.Enqueue((status, null));
            }
        }
    }

    /// <summary>The next share creations make the share but answer with an error, as when the answer is lost on the way.</summary>
    internal void LoseCreateAnswers(int count) => Volatile.Write(ref loseNextCreateAnswers, count);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var uri = request.RequestUri!;
        var call = new BoldStubCall(request.Method.Method, uri.AbsolutePath, uri.Query, body, request.Headers.Authorization?.ToString());
        calls.Enqueue(call);
        if (uri.Host != "api.boldsmartlock.com" || uri.Scheme != "https") {
            return Status(HttpStatusCode.BadGateway);
        }

        var expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{KeyId}:{Secret}"));
        if (call.Authorization != expected) {
            return Status(HttpStatusCode.Unauthorized);
        }

        if (Unreachable) {
            throw new HttpRequestException("Bold cannot be reached.");
        }

        if (Down is { } down) {
            return Status(down);
        }

        await Task.Delay(Latency, cancellationToken);
        if (call is { Method: "GET", Path: "/v2/shares" }) {
            return ListShares(HttpUtility.ParseQueryString(call.Query));
        }

        if (call is { Method: "POST", Path: "/v2/shares" }) {
            return CreateShare(call.Body!);
        }

        if (call.Method == "DELETE" && call.Path.StartsWith("/v2/shares/", StringComparison.Ordinal) &&
            long.TryParse(call.Path["/v2/shares/".Length..], out var id)) {
            return DeleteShare(id);
        }

        return Status(HttpStatusCode.NotFound);
    }

    private HttpResponseMessage ListShares(System.Collections.Specialized.NameValueCollection query)
    {
        if (query["organizationId"] != OrganizationId.ToString()) {
            return Status(HttpStatusCode.Forbidden);
        }

        var receiver = long.Parse(query["userIds"]!);
        var offset = int.Parse(query["offset"] ?? "0");
        var size = Math.Min(int.Parse(query["size"] ?? "100"), 100);
        List<BoldStubShare> found;
        lock (gate) {
            found = [.. shares.Where(share => share.ReceiverId == receiver).Skip(offset).Take(size)];
        }

        var items = found.Select(share => {
            var item = new JsonObject { ["id"] = share.Id };
            if (share.ExternalId is not null && !ListsOmitExternalIds) {
                item["externalId"] = share.ExternalId;
            }

            if (share.WebKey is not null) {
                item["webKey"] = share.WebKey;
            }

            return item;
        });
        return Json(new JsonArray([.. items]).ToJsonString());
    }

    private HttpResponseMessage CreateShare(string body)
    {
        (HttpStatusCode Status, string? Body)? scripted = null;
        lock (gate) {
            if (createAnswers.Count > 0) {
                scripted = createAnswers.Dequeue();
            }
        }

        if (scripted is { } answer) {
            return Status(answer.Status, answer.Body);
        }

        var json = JsonNode.Parse(body)!.AsObject();
        var externalId = json["externalId"]?.GetValue<string>();
        BoldStubShare share;
        lock (gate) {
            if (externalId is not null && shares.Any(existing => existing.ExternalId == externalId)) {
                return Status(HttpStatusCode.Conflict, """{"code":"DuplicateShareExternalId","errorCode":"DuplicateShareExternalId","message":"Duplicate external id"}""");
            }

            share = new BoldStubShare(nextShareId++, externalId, json["receiver"]!["userId"]!.GetValue<long>(),
                json["source"]!["deviceId"]?.GetValue<long>(), json["source"]!["deviceGroupId"]?.GetValue<long>(),
                json["createWebKey"]?.GetValue<bool>() == true && !OmitWebKey ? Link() : null, json);
            shares.Add(share);
        }

        if (Interlocked.Decrement(ref loseNextCreateAnswers) >= 0) {
            return Status(HttpStatusCode.InternalServerError, "lost");
        }

        var created = new JsonObject { ["shareId"] = share.Id };
        if (share.WebKey is not null) {
            created["webKey"] = share.WebKey;
        }

        return Json(created.ToJsonString());
    }

    private HttpResponseMessage DeleteShare(long id)
    {
        if (DeleteAnswer is { } answer) {
            return Status(answer);
        }

        lock (gate) {
            return shares.RemoveAll(share => share.Id == id) == 0 ? Status(HttpStatusCode.NotFound) : Json("{}");
        }
    }

    private string Link() => $"https://{LinkHost}/{Guid.NewGuid()}";

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Status(HttpStatusCode status, string? body = null) =>
        new(status) { Content = new StringContent(body ?? "{}", Encoding.UTF8, "application/json") };
}
