using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

[TestClass]
public sealed class AccessPoliciesTests
{
    private const string Path = "/access/policies/overig";

    private static JsonObject Body(string mode = "auto", params string[] groups) => new()
    {
        ["mode"] = mode,
        ["groups"] = new JsonArray([.. groups.Select(group => JsonValue.Create(group))]),
        ["monthlyLimit"] = 3,
        ["days"] = new JsonArray(0, 1, 2),
        ["start"] = 540,
        ["end"] = 1020,
        ["maximumDuration"] = 240,
        ["locks"] = new JsonArray("voordeur-grote-gebouw"),
        ["allowOvernight"] = false,
    };

    private static Task<HttpResponseMessage> PutAsync(AccessTestHost host, JsonObject body, string ifMatch = "\"unsaved\"", string path = Path) =>
        host.SendWithTokenAsync(HttpMethod.Put, path, TestTokens.Karin(), body.ToJsonString(), ifMatch: ifMatch);

    private static async Task<JsonElement> GetAsync(AccessTestHost host)
    {
        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access/policies", TestTokens.Manager());
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return await ApiBody.DataAsync(response);
    }

    private static JsonElement Category(JsonElement policies, string category) =>
        policies.EnumerateArray().Single(policy => policy.GetProperty("category").GetString() == category);

    private static string?[] Strings(JsonElement array) => [.. array.EnumerateArray().Select(item => item.GetString())];

    private static int[] Numbers(JsonElement array) => [.. array.EnumerateArray().Select(item => item.GetInt32())];

    [TestMethod]
    public async Task EveryCategoryHasTheDefaultsUntilItIsSaved()
    {
        await using var host = await AccessTestHost.StartAsync();

        var policies = await GetAsync(host);

        CollectionAssert.AreEqual(
            new[] { "draaidag", "afwijkende-draaidag", "kamp", "ophalen-uitleen-materiaal", "voorbereiden-opruimen-programma", "overig" },
            policies.EnumerateArray().Select(policy => policy.GetProperty("category").GetString()).ToArray());
        foreach (var policy in policies.EnumerateArray()) {
            Assert.AreEqual("review", policy.GetProperty("mode").GetString());
            Assert.IsEmpty(Strings(policy.GetProperty("groups")));
            Assert.AreEqual("unsaved", policy.GetProperty("revision").GetString());
            Assert.IsFalse(policy.TryGetProperty("updatedAt", out _));
            Assert.IsFalse(policy.TryGetProperty("updatedBy", out _));
            CollectionAssert.AreEqual(new[] { "voordeur-grote-gebouw", "voordeur-kleine-gebouw" }, Strings(policy.GetProperty("locks")));
        }

        AssertRules(Category(policies, "draaidag"), 4, [5], 540, 1020, 240);
        AssertRules(Category(policies, "afwijkende-draaidag"), 2, [0, 1, 2, 3, 4, 5, 6], 540, 1020, 240);
        AssertRules(Category(policies, "kamp"), 2, [4, 5, 6], 540, 1080, 5760);
        AssertRules(Category(policies, "ophalen-uitleen-materiaal"), 2, [0, 1, 2, 3, 4, 5, 6], 540, 1020, 240);
        AssertRules(Category(policies, "voorbereiden-opruimen-programma"), 2, [4, 5], 960, 1260, 120);
        AssertRules(Category(policies, "overig"), 2, [0, 1, 2, 3, 4, 5, 6], 540, 1020, 240);
    }

    private static void AssertRules(JsonElement policy, int limit, int[] days, int start, int end, int maximumDuration)
    {
        Assert.AreEqual(limit, policy.GetProperty("monthlyLimit").GetInt32());
        CollectionAssert.AreEqual(days, Numbers(policy.GetProperty("days")));
        Assert.AreEqual(start, policy.GetProperty("start").GetInt32());
        Assert.AreEqual(end, policy.GetProperty("end").GetInt32());
        Assert.AreEqual(maximumDuration, policy.GetProperty("maximumDuration").GetInt32());
        Assert.IsFalse(policy.GetProperty("allowOvernight").GetBoolean());
    }

    [TestMethod]
    public async Task SavingCreatesThePolicyWithWhoAndWhen()
    {
        // The token is read against this clock too, so it is the present, with a fraction of a second that is not stored.
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddMilliseconds(500);
        await using var host = await AccessTestHost.StartAsync(builder => builder.Services.AddSingleton<TimeProvider>(new FixedAccessClock(now)));
        host.Groups.Add("leiding@scpp.nl");

        using var response = await PutAsync(host, Body("auto", "  Leiding@SCPP.nl "));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var saved = await ApiBody.DataAsync(response);
        Assert.AreEqual("overig", saved.GetProperty("category").GetString());
        Assert.AreEqual("auto", saved.GetProperty("mode").GetString());
        CollectionAssert.AreEqual(new[] { "leiding@scpp.nl" }, Strings(saved.GetProperty("groups")));
        Assert.AreEqual(host.Cloud.Policies.Revision("overig"), saved.GetProperty("revision").GetString());
        Assert.AreEqual(AccessTestHost.Instant(now), saved.GetProperty("updatedAt").GetString());
        Assert.AreEqual("karin@scpp.nl", saved.GetProperty("updatedBy").GetProperty("email").GetString());
        Assert.AreEqual("Karin Willems", saved.GetProperty("updatedBy").GetProperty("name").GetString());
        var policies = await GetAsync(host);
        Assert.AreEqual(saved.GetRawText(), Category(policies, "overig").GetRawText());
        Assert.AreEqual("unsaved", Category(policies, "kamp").GetProperty("revision").GetString());
        var fields = host.Cloud.Policies.Fields("overig")!;
        Assert.AreEqual("auto", fields["mode"]!["stringValue"]!.GetValue<string>());
        Assert.AreEqual("3", fields["monthlyLimit"]!["integerValue"]!.GetValue<string>());
        Assert.IsFalse(fields.ContainsKey("expiresAt"), "a policy does not expire");
        var write = host.Cloud.Policies.Calls.Single(call => call.Method == "PATCH");
        Assert.Contains("currentDocument.exists=false", write.Query);
        Assert.AreEqual("Bearer service-account-token", write.Authorization);
    }

    [TestMethod]
    public async Task ALaterSaveNeedsTheRevisionSeenLast()
    {
        await using var host = await AccessTestHost.StartAsync();
        using var first = await PutAsync(host, Body("review"));
        var revision = (await ApiBody.DataAsync(first)).GetProperty("revision").GetString()!;
        var next = Body("block");
        next["monthlyLimit"] = null;

        using var second = await PutAsync(host, next, AccessTestHost.Quoted(revision));
        using var outdated = await PutAsync(host, Body("review"), AccessTestHost.Quoted(revision));
        using var unsaved = await PutAsync(host, Body("review"));

        Assert.AreEqual(HttpStatusCode.OK, second.StatusCode);
        var saved = await ApiBody.DataAsync(second);
        Assert.AreEqual(JsonValueKind.Null, saved.GetProperty("monthlyLimit").ValueKind);
        Assert.AreNotEqual(revision, saved.GetProperty("revision").GetString());
        Assert.IsFalse(host.Cloud.Policies.Fields("overig")!.ContainsKey("monthlyLimit"), "the limit is removed");
        foreach (var refused in new[] { outdated, unsaved }) {
            Assert.AreEqual(HttpStatusCode.PreconditionFailed, refused.StatusCode);
            var error = await ApiBody.ErrorAsync(refused);
            Assert.AreEqual("precondition-failed", error.GetProperty("code").GetString());
            Assert.Contains("policy", error.GetProperty("message").GetString()!);
        }

        Assert.AreEqual("block", Category(await GetAsync(host), "overig").GetProperty("mode").GetString());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ASaveThatSomebodyElseGotInFrontOfIsRefused(bool existed)
    {
        await using var host = await AccessTestHost.StartAsync();
        if (existed) {
            host.Cloud.Policies.Seed(AccessRequestCategory.Other, PolicyScenario.Automatic);
        }

        var ifMatch = AccessTestHost.Quoted(host.Cloud.Policies.Revision("overig") ?? "unsaved");
        host.Cloud.Policies.BeforeWrite = () => host.Cloud.Policies.Seed(AccessRequestCategory.Other, PolicyScenario.Automatic);

        using var response = await PutAsync(host, Body("block"), ifMatch);

        Assert.AreEqual(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Policies.Writes);
    }

    [TestMethod]
    public async Task ASaveWithoutARevisionIsRefused()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await PutAsync(host, Body(), AccessTestHost.NoIfMatch);

        Assert.AreEqual(HttpStatusCode.PreconditionRequired, response.StatusCode);
        var error = await ApiBody.ErrorAsync(response);
        Assert.AreEqual("precondition-required", error.GetProperty("code").GetString());
        Assert.Contains("policy", error.GetProperty("message").GetString()!);
        Assert.IsEmpty(host.Cloud.Policies.Calls);
    }

    [TestMethod]
    [DataRow("/access/policies/feest")]
    [DataRow("/access/policies/KAMP")]
    [DataRow("/access/policies/2")]
    public async Task AnUnknownCategoryIsNotFound(string path)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await PutAsync(host, Body(), path: path);

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.IsEmpty(host.Cloud.Policies.Calls);
    }

    [TestMethod]
    [DataRow("overig", "monthlyLimit", "0", "monthlyLimit")]
    [DataRow("overig", "monthlyLimit", "1000", "monthlyLimit")]
    [DataRow("overig", "days", "[7]", "days")]
    [DataRow("overig", "days", "[-1]", "days")]
    [DataRow("overig", "days", "[1,1]", "days")]
    [DataRow("draaidag", "days", "[]", "days")]
    [DataRow("draaidag", "days", "[5,6]", "days")]
    [DataRow("overig", "start", "465", "start")]
    [DataRow("overig", "start", "487", "start")]
    [DataRow("overig", "start", "1320", "start")]
    [DataRow("overig", "end", "480", "end")]
    [DataRow("overig", "end", "1335", "end")]
    [DataRow("overig", "end", "1021", "end")]
    [DataRow("overig", "maximumDuration", "0", "maximumDuration")]
    [DataRow("overig", "maximumDuration", "45", "maximumDuration")]
    [DataRow("overig", "maximumDuration", "870", "maximumDuration")]
    [DataRow("kamp", "maximumDuration", "90", "maximumDuration")]
    [DataRow("kamp", "maximumDuration", "5820", "maximumDuration")]
    [DataRow("overig", "locks", "[\"voordeur-grote-gebouw\",\"voordeur-grote-gebouw\"]", "locks")]
    [DataRow("overig", "groups", "[\"leiding@scpp.nl\",\"Leiding@scpp.nl\"]", "groups")]
    [DataRow("overig", "groups", "[\"leiding\"]", "groups")]
    [DataRow("overig", "groups", "[\"leiding@scpp\"]", "groups")]
    [DataRow("overig", "groups", "[\"-leiding@scpp.nl\"]", "groups")]
    [DataRow("overig", "groups", "[\"lei ding@scpp.nl\"]", "groups")]
    [DataRow("overig", "groups", "[null]", "groups")]
    [DataRow("overig", "groups",
        "[\"a@b.nl\",\"b@b.nl\",\"c@b.nl\",\"d@b.nl\",\"e@b.nl\",\"f@b.nl\",\"g@b.nl\",\"h@b.nl\",\"i@b.nl\",\"j@b.nl\",\"k@b.nl\"]", "groups")]
    public async Task AValueOutsideWhatThePageOffersIsRefused(string category, string field, string value, string key)
    {
        await using var host = await AccessTestHost.StartAsync();
        var body = Body("review");
        if (category == "draaidag") {
            body["days"] = new JsonArray(5);
        }

        body[field] = JsonNode.Parse(value);

        using var response = await PutAsync(host, body, path: "/access/policies/" + category);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        var fields = await ApiBody.FieldsAsync(response);
        CollectionAssert.AreEqual(new[] { key }, fields.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.IsEmpty(host.Cloud.Policies.Calls);
    }

    [TestMethod]
    [DataRow("mode", "\"Auto\"")]
    [DataRow("mode", "\"sometimes\"")]
    [DataRow("mode", "1")]
    [DataRow("locks", "[\"kelder\"]")]
    [DataRow("days", "[\"maandag\"]")]
    public async Task AnUnknownValueIsRefused(string field, string value)
    {
        await using var host = await AccessTestHost.StartAsync();
        var body = Body();
        body[field] = JsonNode.Parse(value);

        using var response = await PutAsync(host, body);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.IsEmpty(host.Cloud.Policies.Calls);
    }

    [TestMethod]
    [DataRow("mode")]
    [DataRow("groups")]
    [DataRow("monthlyLimit")]
    [DataRow("days")]
    [DataRow("start")]
    [DataRow("end")]
    [DataRow("maximumDuration")]
    [DataRow("locks")]
    [DataRow("allowOvernight")]
    public async Task AFieldThatIsLeftOutIsRefused(string field)
    {
        await using var host = await AccessTestHost.StartAsync();
        var body = Body();
        body.Remove(field);

        using var response = await PutAsync(host, body);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.IsEmpty(host.Cloud.Policies.Calls);
    }

    [TestMethod]
    [DataRow("groups")]
    [DataRow("days")]
    [DataRow("locks")]
    public async Task AListThatIsNullNeverBecomesARule(string field)
    {
        await using var host = await AccessTestHost.StartAsync();
        var body = Body("review");
        body[field] = null;

        using var response = await PutAsync(host, body);

        // Either refused, or saved as the empty list, which approves nothing.
        if (response.StatusCode == HttpStatusCode.OK) {
            Assert.IsEmpty((await ApiBody.DataAsync(response)).GetProperty(field).EnumerateArray().ToArray());
        } else {
            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [TestMethod]
    public async Task AnUnfinishedRuleIsSaved()
    {
        await using var host = await AccessTestHost.StartAsync();
        var body = Body("auto");
        body["monthlyLimit"] = null;
        body["days"] = new JsonArray();
        body["locks"] = new JsonArray();
        body["start"] = 1020;
        body["end"] = 540;

        using var response = await PutAsync(host, body);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var overig = Category(await GetAsync(host), "overig");
        Assert.IsEmpty(overig.GetProperty("days").EnumerateArray().ToArray());
        Assert.IsEmpty(overig.GetProperty("locks").EnumerateArray().ToArray());
        Assert.IsEmpty(host.Groups.Calls);
    }

    [TestMethod]
    [DataRow("review")]
    [DataRow("block")]
    public async Task GroupsAreNotCheckedWhenNothingIsApprovedAutomatically(string mode)
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Groups.Status = HttpStatusCode.InternalServerError;

        using var response = await PutAsync(host, Body(mode, "onbekend@scpp.nl"));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsEmpty(host.Groups.Calls);
        Assert.AreEqual(0, host.Groups.TokenRequests);
    }

    [TestMethod]
    public async Task GroupsThatCannotApproveAnythingAreNamedByReason()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Groups.Add("leiding@scpp.nl");
        host.Groups.AddWithoutSecurityLabel("nieuwsbrief@scpp.nl");

        using var response = await PutAsync(host, Body("auto", "leiding@scpp.nl", "nieuwsbrief@scpp.nl", "weg@scpp.nl", "ook-weg@scpp.nl"));

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await ApiBody.ErrorAsync(response);
        Assert.AreEqual("validation-failed", error.GetProperty("code").GetString());
        var fields = error.GetProperty("fields");
        CollectionAssert.AreEqual(new[] { "weg@scpp.nl", "ook-weg@scpp.nl" }, Strings(fields.GetProperty("groups-unknown")));
        CollectionAssert.AreEqual(new[] { "nieuwsbrief@scpp.nl" }, Strings(fields.GetProperty("groups-not-security")));
        Assert.IsFalse(fields.TryGetProperty("groups-unreadable", out _));
        Assert.AreEqual(0, host.Cloud.Policies.Writes);
    }

    [TestMethod]
    public async Task AGroupThatMayNotBeReadIsNamed()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Groups.Add("leiding@scpp.nl");
        host.Groups.GetStatus = HttpStatusCode.Forbidden;

        using var response = await PutAsync(host, Body("auto", "leiding@scpp.nl"));

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        CollectionAssert.AreEqual(new[] { "leiding@scpp.nl" }, Strings((await ApiBody.FieldsAsync(response)).GetProperty("groups-unreadable")));
        Assert.AreEqual(0, host.Cloud.Policies.Writes);
    }

    [TestMethod]
    public async Task ASaveIsRefusedWhenGoogleCannotCheckTheGroups()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Groups.Status = HttpStatusCode.InternalServerError;

        using var response = await PutAsync(host, Body("auto", "leiding@scpp.nl"));

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Policies.Writes);
        Assert.DoesNotContain("leiding@", host.LogText());
    }

    [TestMethod]
    public async Task NeitherGroupsNorNamesAreLogged()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Groups.Add("leiding@scpp.nl");

        using var response = await PutAsync(host, Body("auto", "leiding@scpp.nl"));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var logs = host.LogText();
        Assert.Contains("Access policy", logs);
        Assert.DoesNotContain("leiding@", logs);
        Assert.DoesNotContain("karin", logs);
        Assert.DoesNotContain("Karin", logs);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task FirestoreBeingAwayIsUnavailable(bool reading)
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Policies.Status = HttpStatusCode.InternalServerError;

        using var response = reading
            ? await host.SendWithTokenAsync(HttpMethod.Get, "/access/policies", TestTokens.Manager())
            : await PutAsync(host, Body("block"));

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [TestMethod]
    [DataRow("mode", "stringValue", "sometimes")]
    [DataRow("start", "stringValue", "540")]
    [DataRow("start", "integerValue", "3000000000")]
    [DataRow("start", "integerValue", "7")]
    [DataRow("updatedBy", "stringValue", "karin")]
    public async Task ADocumentOfAnUnexpectedShapeIsNotGuessedAt(string field, string type, string value)
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Policies.Seed(AccessRequestCategory.Other, PolicyScenario.Automatic);
        host.Cloud.Policies.Fields("overig")![field] = new JsonObject { [type] = value };

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access/policies", TestTokens.Manager());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("invalid-response", host.LogText());
    }
}
