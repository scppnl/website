using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;

namespace Scpp.Foundation.Booking.Api.UnitTests;
internal sealed record BoldStubShare(long Id, string? ExternalId, long ReceiverId, long? DeviceId, long? DeviceGroupId, string? WebKey, JsonObject Body);
internal sealed record BoldStubUser(long Id, string? ExternalId, JsonObject Body);
internal sealed record BoldStubCall(string Method, string Path, string Query, string? Body, string? Authorization);
internal sealed class BoldWebKeyStub : HttpMessageHandler
{
    internal const long OrganizationId = 142540;
    internal const long LargeFrontDoor = 162489;
    internal const long SmallFrontDoor = 162680;
    internal const long BothFrontDoors = 1891;
    internal const string KeyId = "test-key-id";
    internal const string Secret = "test-key-secret";
    internal const string ApiKeyJson = $$"""{"key_id":"{{KeyId}}","secret":"{{Secret}}"}""";

    private readonly object gate = new();
    private readonly List<BoldStubShare> shares = [];
    private readonly List<BoldStubUser> users = [];
    private readonly Dictionary<long, JsonObject> unknownUserFields = [];
    private readonly ConcurrentQueue<BoldStubCall> calls = new();
    private readonly Queue<(HttpStatusCode Status, string? Body)> createAnswers = new();
    private long nextShareId = 9000;
    private long nextUserId = 5000;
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
    internal IReadOnlyList<BoldStubUser> Users
    {
        get {
            lock (gate) {
                return [.. users];
            }
        }
    }

    /// <summary>Answers a call with an error instead of doing it, as when Bold refuses one operation.</summary>
    internal Func<BoldStubCall, HttpStatusCode?>? Refuse { get; set; }

    /// <summary>When set, the userExternalId filter of the share list is ignored: every share of the organization is listed.</summary>
    internal bool IgnoresShareFilter { get; set; }

    /// <summary>When set, a list of users leaves out the external ids.</summary>
    internal bool UsersOmitExternalIds { get; set; }

    internal BoldStubUser AddUser(string? externalId)
    {
        lock (gate) {
            var user = new BoldStubUser(nextUserId++, externalId, []);
            users.Add(user);
            return user;
        }
    }

    /// <summary>A user as the API makes it for a reservation: a name, the remark, and nothing else.</summary>
    internal BoldStubUser AddTemporaryUser(string reference, string bookingId)
    {
        var user = AddUser(reference);
        user.Body["firstName"] = "Anne";
        user.Body["remarks"] = $"Reservering {bookingId}";
        GiveBoldsShapeOfATemporaryUser(user.Body);
        return user;
    }

    /// <summary>Bold describes the user with a field this API does not model, as with a field spelled differently than expected.</summary>
    internal void AddUnknownUserField(long id, string name, JsonNode? value)
    {
        lock (gate) {
            if (!unknownUserFields.TryGetValue(id, out var fields)) {
                unknownUserFields[id] = fields = [];
            }

            fields[name] = value;
        }
    }

    /// <summary>
    /// What Bold gives every user it makes, fake values: an account with only an id, and the open invitation. A person who accepted
    /// the invitation has a name in the account and no invitation.
    /// </summary>
    private static void GiveBoldsShapeOfATemporaryUser(JsonObject body)
    {
        body["account"] = new JsonObject { ["id"] = 785892 };
        body["invitation"] = new JsonObject
        {
            ["token"] = "fake-invite-token",
            ["url"] = "https://invite.boldsmartlock.com/fake-invite-token",
            ["expiration"] = "2099-01-01T00:00:00Z",
            ["isExpired"] = false,
        };
    }

    /// <summary>Someone changes the external id of a user in the portal.</summary>
    internal void RenameUser(long id, string? externalId)
    {
        lock (gate) {
            var index = users.FindIndex(user => user.Id == id);
            users[index] = users[index] with { ExternalId = externalId };
        }
    }

    /// <summary>How long a call takes before it is answered, as when one operation is slow.</summary>
    internal Func<BoldStubCall, TimeSpan>? DelayFor { get; set; }

    /// <summary>When set, a refusal carries the request it refuses in its error message, as Bold can do.</summary>
    internal bool EchoesRefusedRequests { get; set; }

    internal string LinkHost { get; set; } = "webkey-staging.boldsmartlock.com";
    internal bool OmitWebKey { get; set; }
    internal bool ListsOmitExternalIds { get; set; }

    /// <summary>The length of the times in a list: 8 for <c>08:00:00</c>, 5 for <c>08:00</c>.</summary>
    internal int TimeLength { get; set; } = 8;
    internal bool Unreachable { get; set; }
    internal HttpStatusCode? Down { get; set; }
    internal HttpStatusCode? DeleteAnswer { get; set; }
    internal TimeSpan Latency { get; set; }
    internal BoldStubShare AddShare(string? externalId, long receiverId, long deviceId = LargeFrontDoor)
    {
        lock (gate) {
            var id = nextShareId++;
            var share = new BoldStubShare(id, externalId, receiverId, deviceId, null, Link(), []);
            shares.Add(share);
            return share;
        }
    }
    internal void FailCreates(params HttpStatusCode[] statuses)
    {
        lock (gate) {
            foreach (var status in statuses) {
                createAnswers.Enqueue((status, null));
            }
        }
    }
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
        await Task.Delay(DelayFor?.Invoke(call) ?? TimeSpan.Zero, cancellationToken);
        if (Refuse?.Invoke(call) is { } refused) {
            return Status(refused, EchoesRefusedRequests
                ? new JsonObject { ["code"] = "ValidationError", ["message"] = call.Body }.ToJsonString() : null);
        }

        if (call is { Method: "GET", Path: "/v2/users" }) {
            return ListUsers(HttpUtility.ParseQueryString(call.Query));
        }

        if (call.Method == "GET" && call.Path.StartsWith("/v2/users/", StringComparison.Ordinal) &&
            long.TryParse(call.Path["/v2/users/".Length..], out var singleUserId)) {
            lock (gate) {
                return users.FirstOrDefault(user => user.Id == singleUserId) is { } found
                    ? Json(DescribeUser(found).ToJsonString()) : Status(HttpStatusCode.NotFound);
            }
        }

        if (call is { Method: "POST", Path: "/v2/users" }) {
            return CreateUser(call.Body!);
        }

        if (call.Method == "DELETE" && call.Path.StartsWith("/v2/users/", StringComparison.Ordinal) &&
            long.TryParse(call.Path["/v2/users/".Length..], out var userId)) {
            lock (gate) {
                return users.RemoveAll(user => user.Id == userId) == 0 ? Status(HttpStatusCode.NotFound) : Json("{}");
            }
        }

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

        var externalId = query["userExternalId"];
        var userIds = query["userIds"]?.Split(',').Select(long.Parse).ToList();
        var offset = int.Parse(query["offset"] ?? "0");
        var size = Math.Min(int.Parse(query["size"] ?? "100"), 100);
        List<BoldStubShare> found;
        lock (gate) {
            var owners = userIds ?? users.Where(user => user.ExternalId == externalId).Select(user => user.Id).ToList();
            found = [.. shares.Where(share => IgnoresShareFilter || owners.Contains(share.ReceiverId)).Skip(offset).Take(size)];
        }

        var items = found.Select(share => {
            var item = new JsonObject { ["id"] = share.Id };
            if (share.ExternalId is not null && !ListsOmitExternalIds) {
                item["externalId"] = share.ExternalId;
            }

            if (share.WebKey is not null) {
                item["webKey"] = share.WebKey;
            }

            Describe(item, share.Body);

            return item;
        });
        return Json(new JsonArray([.. items]).ToJsonString());
    }

    /// <summary>The nested shapes of Bold's list: what the request said about source, receiver and period, as Bold reads them back.</summary>
    private void Describe(JsonObject item, JsonObject body)
    {
        if (body["source"] is JsonObject source) {
            item["source"] = source["deviceId"] is { } device
                ? new JsonObject { ["device"] = new JsonObject { ["id"] = device.GetValue<long>() } }
                : new JsonObject { ["deviceGroup"] = new JsonObject { ["id"] = source["deviceGroupId"]?.GetValue<long>() } };
        }

        if (body["receiver"]?["userId"] is { } user) {
            item["receiver"] = new JsonObject { ["user"] = new JsonObject { ["id"] = user.GetValue<long>() } };
        }

        foreach (var field in new[] { "startDate", "startTime", "endDate", "endTime" }) {
            if (body[field]?.GetValue<string>() is { } value) {
                item[field] = field.EndsWith("Time", StringComparison.Ordinal) ? value[..TimeLength] : value;
            }
        }

        if (body["schedule"] is { } schedule) {
            item["schedule"] = schedule.DeepClone();
        }
    }

    private HttpResponseMessage ListUsers(System.Collections.Specialized.NameValueCollection query)
    {
        if (query["organizationId"] != OrganizationId.ToString()) {
            return Status(HttpStatusCode.Forbidden);
        }

        var externalId = query["externalId"];
        List<BoldStubUser> found;
        lock (gate) {
            found = [.. users.Where(user => externalId is null || user.ExternalId == externalId)];
        }

        return Json(new JsonArray([.. found.Select(DescribeUser)]).ToJsonString());
    }

    private JsonObject DescribeUser(BoldStubUser user)
    {
        var item = new JsonObject { ["id"] = user.Id, ["firstName"] = user.Body["firstName"]?.GetValue<string>() };
        if (user.ExternalId is not null && !UsersOmitExternalIds) {
            item["externalId"] = user.ExternalId;
        }

        foreach (var field in new[] { "emailAddress", "phoneNumber", "superUser", "remarks", "account", "invitation" }) {
            if (user.Body.TryGetPropertyValue(field, out var value)) {
                item[field] = value?.DeepClone();
            }
        }

        lock (gate) {
            if (unknownUserFields.TryGetValue(user.Id, out var unknown)) {
                foreach (var (name, value) in unknown) {
                    item[name] = value?.DeepClone();
                }
            }
        }

        return item;
    }

    /// <summary>Bold's answer carries an invitation and its token for a user, which the API must neither keep nor log.</summary>
    private HttpResponseMessage CreateUser(string body)
    {
        var json = JsonNode.Parse(body)!.AsObject();
        BoldStubUser user;
        lock (gate) {
            GiveBoldsShapeOfATemporaryUser(json);
            user = new BoldStubUser(nextUserId++, json["externalId"]?.GetValue<string>(), json);
            users.Add(user);
        }

        return Json(new JsonObject
        {
            ["userId"] = user.Id,
            ["invitation"] = new JsonObject { ["url"] = "https://invite-secret.boldsmartlock.com/token-secret", ["expiration"] = "2099-01-01T00:00:00Z", ["emailMatched"] = false },
            ["token"] = "token-secret",
        }.ToJsonString());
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
