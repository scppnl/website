using System.Net;
using System.Text.Json;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary><c>GET /access-requests</c>: managers read the requests, the ones that start first first.</summary>
[TestClass]
public sealed class ListAccessRequestsTests
{
    private static readonly DateTimeOffset Soon = AccessRequests.Seconds(DateTimeOffset.UtcNow.AddDays(3));

    [TestMethod]
    public async Task NoRequestsIsAnEmptyList()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(0, (await ApiBody.DataAsync(response)).GetArrayLength());
    }

    [TestMethod]
    public async Task EveryRequestIsListedSoonestStartFirst()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending("cccccccccccccccccccc", start: Soon.AddDays(5)));
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved, id: "aaaaaaaaaaaaaaaaaaaa", start: Soon.AddDays(1)));
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Rejected, id: "bbbbbbbbbbbbbbbbbbbb", start: Soon));

        var list = await ListAsync(host, "");

        CollectionAssert.AreEqual(
            new[] { "bbbbbbbbbbbbbbbbbbbb", "aaaaaaaaaaaaaaaaaaaa", "cccccccccccccccccccc" },
            list.Select(item => item.GetProperty("id").GetString()).ToArray());
    }

    [TestMethod]
    public async Task RequestsThatStartTogetherAreOrderedBySubmissionThenId()
    {
        await using var host = await AccessTestHost.StartAsync();
        var earlier = Soon.AddHours(-30);
        host.Cloud.Seed(AccessRequests.Pending("dddddddddddddddddddd", start: Soon, submittedAt: earlier));
        host.Cloud.Seed(AccessRequests.Pending("bbbbbbbbbbbbbbbbbbbb", start: Soon, submittedAt: earlier.AddHours(1)));
        host.Cloud.Seed(AccessRequests.Pending("aaaaaaaaaaaaaaaaaaaa", start: Soon, submittedAt: earlier.AddHours(1)));

        var list = await ListAsync(host, "");

        CollectionAssert.AreEqual(
            new[] { "dddddddddddddddddddd", "aaaaaaaaaaaaaaaaaaaa", "bbbbbbbbbbbbbbbbbbbb" },
            list.Select(item => item.GetProperty("id").GetString()).ToArray());
    }

    [TestMethod]
    [DataRow("pending", "cccccccccccccccccccc")]
    [DataRow("approved", "aaaaaaaaaaaaaaaaaaaa")]
    [DataRow("rejected", "bbbbbbbbbbbbbbbbbbbb")]
    public async Task TheStatusFilterKeepsOnlyThatStatus(string status, string expected)
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending("cccccccccccccccccccc"));
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved, id: "aaaaaaaaaaaaaaaaaaaa"));
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Rejected, id: "bbbbbbbbbbbbbbbbbbbb"));

        var list = await ListAsync(host, "?status=" + status);

        Assert.AreEqual(expected, list.Single().GetProperty("id").GetString());
        Assert.AreEqual(status, list.Single().GetProperty("status").GetString());
        var query = host.Cloud.FirestoreCalls.Single();
        StringAssert.Contains(query.Body, "\"op\":\"EQUAL\"");
        StringAssert.Contains(query.Body, $"\"stringValue\":\"{status}\"");
    }

    [TestMethod]
    public async Task WithoutAFilterTheQueryAsksForTheWholeCollection()
    {
        await using var host = await AccessTestHost.StartAsync();

        await ListAsync(host, "");

        var query = host.Cloud.FirestoreCalls.Single();
        Assert.AreEqual("POST", query.Method);
        Assert.EndsWith("/documents:runQuery", query.Path);
        Assert.DoesNotContain("where", query.Body);
        Assert.Contains("\"collectionId\":\"access-requests\"", query.Body);
        Assert.AreEqual("Bearer service-account-token", query.Authorization);
    }

    [TestMethod]
    [DataRow("status=nonsense")]
    [DataRow("status=Pending")]
    [DataRow("status=")]
    [DataRow("status=0")]
    public async Task AnotherStatusIsABadRequestThatNamesTheField(string query)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests?" + query, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.IsTrue((await ApiBody.FieldsAsync(response)).TryGetProperty("status", out _));
        Assert.IsEmpty(host.Cloud.FirestoreCalls);
    }

    [TestMethod]
    public async Task EveryRequestCarriesTheRevisionAManagerSendsBackWhenChangingIt()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        var item = (await ListAsync(host, "")).Single();

        Assert.AreEqual(host.Cloud.Revision(AccessRequests.Id), item.GetProperty("revision").GetString());
    }

    [TestMethod]
    public async Task ADecidedRequestCarriesItsDecisionAndHistory()
    {
        await using var host = await AccessTestHost.StartAsync();
        var request = AccessRequests.Decided(AccessDecisionOutcome.Approved, "Wil je na afloop de verwarming terugzetten?");
        host.Cloud.Seed(request);

        var item = (await ListAsync(host, "")).Single();

        Assert.AreEqual("approved", item.GetProperty("status").GetString());
        var decision = item.GetProperty("decision");
        Assert.AreEqual("approved", decision.GetProperty("outcome").GetString());
        Assert.AreEqual("karin@scpp.nl", decision.GetProperty("by").GetProperty("email").GetString());
        Assert.AreEqual("Karin Willems", decision.GetProperty("by").GetProperty("name").GetString());
        Assert.AreEqual(AccessTestHost.Instant(request.Decision!.At), decision.GetProperty("at").GetString());
        Assert.AreEqual("Wil je na afloop de verwarming terugzetten?", decision.GetProperty("comment").GetString());
        Assert.IsFalse(decision.GetProperty("notified").GetBoolean());
        var history = item.GetProperty("history").EnumerateArray().ToArray();
        CollectionAssert.AreEqual(new[] { "submitted", "approved" }, history.Select(entry => entry.GetProperty("event").GetString()).ToArray());
        Assert.AreEqual("karin@scpp.nl", history[1].GetProperty("by").GetProperty("email").GetString());
        Assert.IsFalse(history[0].TryGetProperty("by", out _));
        Assert.IsFalse(item.TryGetProperty("expiresAt", out _));
    }

    [TestMethod]
    public async Task ARequestWhoseRetentionHasEndedIsGoneBeforeFirestoreDeletesIt()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending("aaaaaaaaaaaaaaaaaaaa") with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1) });
        host.Cloud.Seed(AccessRequests.Pending("bbbbbbbbbbbbbbbbbbbb"));

        var list = await ListAsync(host, "");

        Assert.AreEqual("bbbbbbbbbbbbbbbbbbbb", list.Single().GetProperty("id").GetString());
    }

    [TestMethod]
    public async Task ARequestWithoutAnNameKeepsANullName()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending() with { Requester = new("mila@scpp.nl", null) });

        var item = (await ListAsync(host, "")).Single();

        Assert.AreEqual(JsonValueKind.Null, item.GetProperty("requester").GetProperty("name").ValueKind);
    }

    [TestMethod]
    public async Task FirestoreThatCannotBeReachedIsServiceUnavailable()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreFailure = new HttpRequestException("connection refused");

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain("connection refused", await response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task ADocumentThatDoesNotLookLikeARequestIsServiceUnavailableNotGuessedAt()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Cloud.CorruptStored(AccessRequests.Id, "status", "stringValue", "archived");

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests", TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [TestMethod]
    public async Task NothingPersonalIsLoggedWhenListing()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        await ListAsync(host, "");

        var logged = host.LogText();
        Assert.Contains("Listed 1 access requests", logged);
        foreach (var secret in new[] { "mila@scpp.nl", "Mila Koster", "Winterkamp", "karin@scpp.nl", "service-account-token" }) {
            Assert.DoesNotContain(secret, logged);
        }
    }

    private static async Task<JsonElement[]> ListAsync(AccessTestHost host, string query)
    {
        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests" + query, TestTokens.Karin());
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = await ApiBody.DataAsync(response);
        return [.. data.EnumerateArray()];
    }
}
