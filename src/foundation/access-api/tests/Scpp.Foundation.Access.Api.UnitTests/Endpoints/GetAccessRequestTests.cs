using System.Net;
using System.Text.Json;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary><c>GET /access-requests/{id}</c>: managers read one request.</summary>
[TestClass]
public sealed class GetAccessRequestTests
{
    [TestMethod]
    public async Task APendingRequestIsReturnedWithoutADecision()
    {
        await using var host = await AccessTestHost.StartAsync();
        var request = AccessRequests.Pending();
        host.Cloud.Seed(request);

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests/" + AccessRequests.Id, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.AreEqual(AccessRequests.Id, root.GetProperty("id").GetString());
        Assert.AreEqual("mila@scpp.nl", root.GetProperty("requester").GetProperty("email").GetString());
        Assert.AreEqual("Mila Koster", root.GetProperty("requester").GetProperty("name").GetString());
        CollectionAssert.AreEqual(new[] { "voordeur-grote-gebouw", "magazijn-buitendeur" },
            root.GetProperty("locks").EnumerateArray().Select(item => item.GetString()).ToArray());
        Assert.AreEqual(AccessTestHost.Instant(request.Start), root.GetProperty("start").GetString());
        Assert.AreEqual(AccessTestHost.Instant(request.End), root.GetProperty("end").GetString());
        Assert.AreEqual("Winterkamp welpen: opbouw.", root.GetProperty("reason").GetString());
        Assert.AreEqual("pending", root.GetProperty("status").GetString());
        Assert.AreEqual(AccessTestHost.Instant(request.SubmittedAt), root.GetProperty("submittedAt").GetString());
        Assert.IsFalse(root.TryGetProperty("decision", out _));
        var history = root.GetProperty("history").EnumerateArray().Single();
        Assert.AreEqual("submitted", history.GetProperty("event").GetString());
        Assert.IsFalse(history.GetProperty("revised").GetBoolean());
        Assert.IsFalse(history.TryGetProperty("notified", out _));
    }

    [TestMethod]
    public async Task ADecidedRequestIsReturnedWithItsDecision()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Rejected, "Dan is het gebouw verhuurd."));

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests/" + AccessRequests.Id, TestTokens.Karin());

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual("rejected", body.RootElement.GetProperty("status").GetString());
        Assert.AreEqual("Dan is het gebouw verhuurd.", body.RootElement.GetProperty("decision").GetProperty("comment").GetString());
    }

    [TestMethod]
    public async Task ReadingAskedFirestoreForThatOneDocumentAsTheServiceAccount()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests/" + AccessRequests.Id, TestTokens.Karin());

        var call = host.Cloud.FirestoreCalls.Single();
        Assert.AreEqual("GET", call.Method);
        Assert.AreEqual($"/v1/projects/{AccessTestHost.ProjectId}/databases/(default)/documents/access-requests/{AccessRequests.Id}", call.Path);
        Assert.AreEqual("Bearer service-account-token", call.Authorization);
    }

    [TestMethod]
    public async Task AnUnknownRequestIsNotFound()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests/" + AccessRequests.Id, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    [TestMethod]
    [DataRow("abc123")]
    [DataRow("BBVjr4TU7Jtyj5c47tW")]
    [DataRow("BBVjr4TU7Jtyj5c47tWdX")]
    [DataRow("BBVjr4TU7Jtyj5c47t%2E%2E")]
    [DataRow("BBVjr4TU7Jtyj5c47t-d")]
    [DataRow("BBVjr4TU7Jtyj5c47t%20d")]
    public async Task AnIdThatCouldNeverExistIsNotFoundWithoutAskingFirestore(string id)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests/" + id, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.IsEmpty(host.Cloud.FirestoreCalls);
    }

    [TestMethod]
    public async Task ARequestWhoseRetentionHasEndedIsNotFound()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending() with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1) });

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests/" + AccessRequests.Id, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    [TestMethod]
    public async Task FirestoreThatAnswersWithAnErrorIsServiceUnavailable()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreAnswers(HttpStatusCode.InternalServerError);

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests/" + AccessRequests.Id, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        StringAssert.Contains(host.LogText(), "provider-error");
    }

    [TestMethod]
    public async Task AnAnswerThatIsNotARequestIsServiceUnavailable()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreAnswers(HttpStatusCode.OK);

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests/" + AccessRequests.Id, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        StringAssert.Contains(host.LogText(), "invalid-response");
    }
}
