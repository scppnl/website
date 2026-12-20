using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>
/// Stands in for the Bold API: the users it knows, the shares that exist and what it was asked. It answers like the documented
/// API and refuses everything the service has no business doing, such as creating a user, which it records as a forbidden call.
/// </summary>
internal sealed class BoldStub : HttpMessageHandler
{
    internal const long OrganizationId = 142540;
    internal const string KeyId = "test-key-id";
    internal const string Secret = "test-key-secret";
    internal const string ApiKeyJson = $$"""{"key_id":"{{KeyId}}","secret":"{{Secret}}"}""";

    /// <summary>The Bold device of each lock, in the order of the <c>AccessLockId</c> values.</summary>
    internal static readonly long[] Devices = [162489, 162680, 128439, 162672];

    private readonly object gate = new();
    private readonly List<(long Id, string? Email)> users = [];
    private readonly List<BoldShareRecord> shares = [];
    private readonly ConcurrentQueue<BoldCall> calls = new();
    private readonly ConcurrentQueue<string> forbidden = new();
    private readonly Queue<(HttpStatusCode Status, string? Body)> createAnswers = new();
    private long nextShareId = 9000;
    private int loseNextCreateAnswers;

    internal BoldStub()
    {
        AddUser("mila@scpp.nl", 5001);
        // The requesters of the submit tests: the default test token's, and the other members that submit.
        AddUser("member@scpp.nl", 5101);
        AddUser("private.person@scpp.nl", 5102);
        AddUser("daan@scpp.nl", 5103);
        AddUser("mila-other@scpp.nl", 5104);
    }

    /// <summary>Every request, in order.</summary>
    internal IReadOnlyList<BoldCall> Calls => [.. calls];

    /// <summary>Requests the API must never make (anything that creates or changes a user, invitations, ...).</summary>
    internal IReadOnlyList<string> ForbiddenCalls => [.. forbidden];

    internal IReadOnlyList<BoldShareRecord> Shares
    {
        get {
            lock (gate) {
                return [.. shares];
            }
        }
    }

    /// <summary>When set, the lists of users and of shares hold a <c>null</c> entry: a successful answer that is not usable.</summary>
    internal bool ListsHoldNull { get; set; }

    /// <summary>When set, no request gets an answer at all: the connection fails, as when Bold cannot be reached.</summary>
    internal bool Unreachable { get; set; }

    /// <summary>When set, every request is answered with this status, as if Bold were down or refused the key.</summary>
    internal HttpStatusCode? Down { get; set; }

    /// <summary>
    /// When set, a list of shares leaves out the external ids, as the documented example of Bold's list does: the API must then
    /// neither recognize its own shares by it nor ever delete one it cannot recognize.
    /// </summary>
    internal bool ListsOmitExternalIds { get; set; }

    /// <summary>Runs before a share is made, to let something else happen in between, such as another manager deciding.</summary>
    internal Func<Task>? BeforeCreateAsync { get; set; }

    /// <summary>Runs before the shares are listed, to let something else happen in between, such as another manager deciding.</summary>
    internal Func<Task>? BeforeListAsync { get; set; }

    /// <summary>Runs before the users are searched, to let something else happen while Bold is being asked, such as a reservation being approved.</summary>
    internal Func<Task>? BeforeUserSearchAsync { get; set; }

    /// <summary>How long Bold takes to answer a search for users, as when it is slow.</summary>
    internal TimeSpan UserLatency { get; set; }

    /// <summary>How long Bold takes to answer a list of shares, as when it is slow.</summary>
    internal TimeSpan ShareLatency { get; set; }

    /// <summary>Someone removes a share in the Portal.</summary>
    internal void RemoveShare(long id)
    {
        lock (gate) {
            shares.RemoveAll(share => share.Id == id);
        }
    }

    internal void AddUser(string? email, long id)
    {
        lock (gate) {
            users.Add((id, email));
        }
    }

    internal void RemoveUsers()
    {
        lock (gate) {
            users.Clear();
        }
    }

    /// <summary>A share that was made by someone else, in the Portal for example.</summary>
    internal BoldShareRecord AddForeignShare(long deviceId, long userId, string? externalId = null)
    {
        lock (gate) {
            var share = new BoldShareRecord(nextShareId++, deviceId, userId, externalId);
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

    /// <summary>The next share creation is refused with this status and JSON body, as Bold does with a reason.</summary>
    internal void FailCreate(HttpStatusCode status, string json)
    {
        lock (gate) {
            createAnswers.Enqueue((status, json));
        }
    }

    /// <summary>The next share creations make the share but answer with an error, as when the answer is lost on the way.</summary>
    internal void LoseCreateAnswers(int count) => Volatile.Write(ref loseNextCreateAnswers, count);

    internal void AssertNothingForbidden() => Assert.AreEqual(0, forbidden.Count, "Forbidden Bold calls: " + string.Join("; ", forbidden));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var uri = request.RequestUri!;
        var call = new BoldCall(request.Method.Method, uri.AbsolutePath, uri.Query, body);
        calls.Enqueue(call);
        if (uri.Host != "api.boldsmartlock.com" || uri.Scheme != "https") {
            forbidden.Enqueue($"{call.Method} {uri}");
            return Status(HttpStatusCode.BadGateway);
        }

        var expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{KeyId}:{Secret}"));
        if (request.Headers.Authorization?.ToString() != expected) {
            return Status(HttpStatusCode.Unauthorized);
        }

        if (Unreachable) {
            throw new HttpRequestException("Bold cannot be reached.");
        }

        if (Down is { } down) {
            return Status(down);
        }

        return await RouteAsync(call, cancellationToken);
    }

    private async Task<HttpResponseMessage> RouteAsync(BoldCall call, CancellationToken cancellationToken)
    {
        var query = HttpUtility.ParseQueryString(call.Query);
        if (ListsHoldNull && call is { Method: "GET", Path: "/v2/users" or "/v2/shares" }) {
            return Json(["null"]);
        }

        if (call is { Method: "GET", Path: "/v2/users" }) {
            if (BeforeUserSearchAsync is { } beforeSearch) {
                await beforeSearch();
            }

            await Task.Delay(UserLatency, cancellationToken);
            return ListUsers(query);
        }

        if (call is { Method: "GET", Path: "/v2/shares" }) {
            if (BeforeListAsync is { } before) {
                await before();
            }

            await Task.Delay(ShareLatency, cancellationToken);
            return ListShares(query);
        }

        if (call is { Method: "POST", Path: "/v2/shares" }) {
            return await CreateShareAsync(call.Body!);
        }

        if (call.Method == "DELETE" && call.Path.StartsWith("/v2/shares/", StringComparison.Ordinal) &&
            long.TryParse(call.Path["/v2/shares/".Length..], out var id)) {
            return DeleteShare(id);
        }

        forbidden.Enqueue($"{call.Method} {call.Path}");
        return Status(HttpStatusCode.NotFound);
    }

    private HttpResponseMessage ListUsers(System.Collections.Specialized.NameValueCollection query)
    {
        if (query["organizationId"] != OrganizationId.ToString()) {
            return Status(HttpStatusCode.Forbidden);
        }

        // Bold's search is a wildcard over names, phone numbers and e-mail addresses.
        var search = query["search"] ?? "";
        List<(long Id, string? Email)> found;
        lock (gate) {
            found = [.. users.Where(user => user.Email?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)];
        }

        return Json(Page(found, query).Select(user => new JsonObject { ["id"] = user.Id, ["emailAddress"] = user.Email }.ToJsonString()));
    }

    private HttpResponseMessage ListShares(System.Collections.Specialized.NameValueCollection query)
    {
        if (query["organizationId"] != OrganizationId.ToString()) {
            return Status(HttpStatusCode.Forbidden);
        }

        var userId = long.Parse(query["userIds"]!);
        var deviceId = long.Parse(query["deviceIds"]!);
        List<BoldShareRecord> found;
        lock (gate) {
            found = [.. shares.Where(share => share.UserId == userId && share.DeviceId == deviceId)];
        }

        return Json(Page(found, query).Select(share => Describe(ListsOmitExternalIds ? share with { ExternalId = null } : share)));
    }

    /// <summary>A share as <c>GET /v2/shares</c> lists it: the external id only when there is one, the device and the user nested.</summary>
    private static string Describe(BoldShareRecord share)
    {
        var item = new JsonObject { ["id"] = share.Id };
        if (share.ExternalId is not null) {
            item["externalId"] = share.ExternalId;
        }

        if (share.Body is { } body && body.TryGetProperty("autoRemoveAfter", out var autoRemoveAfter)) {
            // Bold lists the field with the moment it works out from it, an ISO 8601 date-time with a time zone; the API only has to ignore both.
            item["autoRemoveAfter"] = autoRemoveAfter.GetString();
            item["autoRemoveDate"] = "2030-07-17T15:00:00+02:00";
        }

        item["source"] = new JsonObject { ["device"] = new JsonObject { ["id"] = share.DeviceId } };
        item["receiver"] = new JsonObject { ["user"] = new JsonObject { ["id"] = share.UserId } };
        return item.ToJsonString();
    }

    private async Task<HttpResponseMessage> CreateShareAsync(string body)
    {
        if (BeforeCreateAsync is { } before) {
            await before();
        }

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement.Clone();
        lock (gate) {
            if (createAnswers.TryDequeue(out var answer)) {
                return answer.Body is { } json ? Json(json, answer.Status) : Status(answer.Status);
            }

            // Like Bold, refuse a share that leaves out what its reference requires, instead of accepting any body.
            if (!HasRequiredShareFields(root)) {
                return Json("""{"message":"Invalid input","code":"invalidInputErrorError","errorMessage":"Invalid input","errorCode":"invalidInputErrorError"}""", HttpStatusCode.BadRequest);
            }

            var externalId = root.GetProperty("externalId").GetString();
            if (shares.Exists(share => share.ExternalId == externalId)) {
                return Json("""{"message":"A share with this external id already exists in the organization","code":"DuplicateShareExternalId"}""", HttpStatusCode.Conflict);
            }

            var share = new BoldShareRecord(nextShareId++, root.GetProperty("source").GetProperty("deviceId").GetInt64(),
                root.GetProperty("receiver").GetProperty("userId").GetInt64(), externalId, root);
            shares.Add(share);
            if (Volatile.Read(ref loseNextCreateAnswers) > 0) {
                Interlocked.Decrement(ref loseNextCreateAnswers);
                return Status(HttpStatusCode.InternalServerError);
            }

            return Json($$"""{"shareId":{{share.Id}}}""");
        }
    }

    /// <summary>What <c>POST /v2/shares</c> requires according to Bold's API reference.</summary>
    private static bool HasRequiredShareFields(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("organizationId", out var organization) && organization.ValueKind == JsonValueKind.Number
        && Has(root, "permissions", "administrate", "remoteActivate", "assignKeyfob", "setPinCode")
        && (Has(root, "source", "deviceId") || Has(root, "source", "deviceGroupId"))
        && (Has(root, "receiver", "userId") || Has(root, "receiver", "userGroupId"))
        && Has(root, "personalSettings", "notifications")
        && HasValidAutoRemoveAfter(root);

    /// <summary>Bold accepts <c>autoRemoveAfter</c> as <c>WEEK</c>, <c>MONTH</c> or <c>YEAR</c> and refuses anything else.</summary>
    private static bool HasValidAutoRemoveAfter(JsonElement root) =>
        !root.TryGetProperty("autoRemoveAfter", out var value)
        || value is { ValueKind: JsonValueKind.String } && value.GetString() is "WEEK" or "MONTH" or "YEAR";

    /// <summary>Whether <paramref name="name"/> is an object that holds every one of <paramref name="members"/>.</summary>
    private static bool Has(JsonElement root, string name, params string[] members) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object && members.All(member => value.TryGetProperty(member, out _));

    private HttpResponseMessage DeleteShare(long id)
    {
        lock (gate) {
            return shares.RemoveAll(share => share.Id == id) > 0 ? Json("{}") : Status(HttpStatusCode.NotFound);
        }
    }

    private static IEnumerable<T> Page<T>(List<T> items, System.Collections.Specialized.NameValueCollection query) =>
        items.Skip(int.Parse(query["offset"] ?? "0")).Take(int.Parse(query["size"] ?? "50"));

    private static HttpResponseMessage Json(IEnumerable<string> items) => Json("[" + string.Join(',', items) + "]");

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status) { Content = new StringContent("private provider body") };
}
