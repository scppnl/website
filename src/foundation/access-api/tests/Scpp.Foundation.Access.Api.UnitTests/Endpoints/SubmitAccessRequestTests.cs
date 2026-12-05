using System.Net;
using System.Text.Json;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary><c>POST /access-requests</c>: any signed-in user submits, the requester comes from the token, the request is stored.</summary>
[TestClass]
public sealed class SubmitAccessRequestTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(10).AddTicks(-DateTimeOffset.UtcNow.Ticks % TimeSpan.TicksPerSecond);

    [TestMethod]
    public async Task AMemberGetsTheCreatedRequestBack()
    {
        await using var host = await AccessTestHost.StartAsync();
        var token = TestTokens.Create(new TokenSpec { Email = "mila@scpp.nl", Name = "Mila Koster" });
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", token, AccessTestHost.SubmitJson(Start, TimeSpan.FromHours(6)));

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        var id = root.GetProperty("id").GetString()!;
        Assert.AreEqual($"/access-requests/{id}", response.Headers.Location!.OriginalString);
        Assert.AreEqual("mila@scpp.nl", root.GetProperty("requester").GetProperty("email").GetString());
        Assert.AreEqual("Mila Koster", root.GetProperty("requester").GetProperty("name").GetString());
        CollectionAssert.AreEqual(new[] { "voordeur-grote-gebouw", "magazijn-buitendeur" },
            root.GetProperty("locks").EnumerateArray().Select(item => item.GetString()).ToArray());
        Assert.AreEqual(AccessTestHost.Instant(Start), root.GetProperty("start").GetString());
        Assert.AreEqual(AccessTestHost.Instant(Start.AddHours(6)), root.GetProperty("end").GetString());
        Assert.AreEqual(AccessTestHost.Reason, root.GetProperty("reason").GetString());
        Assert.AreEqual("pending", root.GetProperty("status").GetString());
        var submittedAt = DateTimeOffset.Parse(root.GetProperty("submittedAt").GetString()!);
        Assert.IsTrue(submittedAt >= before && submittedAt <= DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.EndsWith("Z", root.GetProperty("submittedAt").GetString()!);
        var history = root.GetProperty("history").EnumerateArray().Single();
        Assert.AreEqual("submitted", history.GetProperty("event").GetString());
        Assert.AreEqual(root.GetProperty("submittedAt").GetString(), history.GetProperty("at").GetString());
        Assert.IsFalse(history.GetProperty("revised").GetBoolean());
    }

    [TestMethod]
    public async Task APendingRequestHasNoDecisionAndNoRetentionDate()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid());

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.IsFalse(body.RootElement.TryGetProperty("decision", out _));
        Assert.IsFalse(body.RootElement.TryGetProperty("expiresAt", out _));
    }

    [TestMethod]
    public async Task TheRequesterIsTheSignedInUserNeverTheBody()
    {
        await using var host = await AccessTestHost.StartAsync();
        var token = TestTokens.Create(new TokenSpec { Email = "Mila@SCPP.nl", Name = "Mila Koster" });
        var body = AccessTestHost.SubmitJson(Start, TimeSpan.FromHours(2))[..^1] +
            ""","requester":{"email":"karin@scpp.nl","name":"Karin Willems"},"status":"approved","submittedAt":"2020-01-01T00:00:00Z","id":"chosen"}""";

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", token, body);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual("mila@scpp.nl", created.RootElement.GetProperty("requester").GetProperty("email").GetString());
        Assert.AreNotEqual("chosen", created.RootElement.GetProperty("id").GetString());
        Assert.AreEqual("pending", created.RootElement.GetProperty("status").GetString());
        var fields = StoredFields(host.Cloud.FirestoreCalls.Single());
        Assert.AreEqual("mila@scpp.nl", fields.GetProperty("requester").GetProperty("mapValue").GetProperty("fields").GetProperty("email").GetProperty("stringValue").GetString());
        Assert.DoesNotContain("karin", host.Cloud.FirestoreCalls.Single().Body);
    }

    [TestMethod]
    public async Task TheStoredDocumentFollowsTheSchema()
    {
        await using var host = await AccessTestHost.StartAsync();
        var token = TestTokens.Create(new TokenSpec { Email = "mila@scpp.nl", Name = "Mila Koster" });

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", token, AccessTestHost.SubmitJson(Start, TimeSpan.FromHours(6), "  Winterkamp welpen: opbouw.  "));

        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var call = host.Cloud.FirestoreCalls.Single();
        var fields = StoredFields(call);
        Assert.AreEqual(created.RootElement.GetProperty("id").GetString(), call.DocumentId);
        var requester = fields.GetProperty("requester").GetProperty("mapValue").GetProperty("fields");
        Assert.AreEqual("mila@scpp.nl", requester.GetProperty("email").GetProperty("stringValue").GetString());
        Assert.AreEqual("Mila Koster", requester.GetProperty("name").GetProperty("stringValue").GetString());
        CollectionAssert.AreEqual(new[] { "voordeur-grote-gebouw", "magazijn-buitendeur" },
            fields.GetProperty("locks").GetProperty("arrayValue").GetProperty("values").EnumerateArray().Select(item => item.GetProperty("stringValue").GetString()).ToArray());
        Assert.AreEqual(AccessTestHost.Instant(Start), fields.GetProperty("start").GetProperty("timestampValue").GetString());
        Assert.AreEqual(AccessTestHost.Instant(Start.AddHours(6)), fields.GetProperty("end").GetProperty("timestampValue").GetString());
        Assert.AreEqual("Winterkamp welpen: opbouw.", fields.GetProperty("reason").GetProperty("stringValue").GetString());
        Assert.AreEqual("pending", fields.GetProperty("status").GetProperty("stringValue").GetString());
        Assert.AreEqual(created.RootElement.GetProperty("submittedAt").GetString(), fields.GetProperty("submittedAt").GetProperty("timestampValue").GetString());
        var entry = fields.GetProperty("history").GetProperty("arrayValue").GetProperty("values").EnumerateArray().Single().GetProperty("mapValue").GetProperty("fields");
        Assert.AreEqual("submitted", entry.GetProperty("event").GetProperty("stringValue").GetString());
        Assert.AreEqual(created.RootElement.GetProperty("submittedAt").GetString(), entry.GetProperty("at").GetProperty("timestampValue").GetString());
        Assert.IsFalse(entry.GetProperty("revised").GetProperty("booleanValue").GetBoolean());
        Assert.IsFalse(fields.TryGetProperty("decision", out _));
    }

    [TestMethod]
    public async Task TheDocumentExpiresThreeMonthsAfterTheEnd()
    {
        await using var host = await AccessTestHost.StartAsync();
        var start = new DateTimeOffset(DateTime.UtcNow.Year + 1, 12, 28, 16, 0, 0, TimeSpan.Zero);

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid(), AccessTestHost.SubmitJson(start, TimeSpan.FromHours(6)));

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var expiresAt = StoredFields(host.Cloud.FirestoreCalls.Single()).GetProperty("expiresAt").GetProperty("timestampValue").GetString();
        Assert.AreEqual($"{start.Year + 1}-03-28T22:00:00Z", expiresAt);
    }

    [TestMethod]
    public async Task AnUnknownNameIsStoredAsNull()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid());

        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual(JsonValueKind.Null, created.RootElement.GetProperty("requester").GetProperty("name").ValueKind);
        var requester = StoredFields(host.Cloud.FirestoreCalls.Single()).GetProperty("requester").GetProperty("mapValue").GetProperty("fields");
        Assert.IsTrue(requester.GetProperty("name").TryGetProperty("nullValue", out _));
    }

    [TestMethod]
    public async Task TimesWithAnOffsetAreStoredAsUtc()
    {
        await using var host = await AccessTestHost.StartAsync();
        var start = Start.ToOffset(TimeSpan.FromHours(1));
        var body = $$"""{"locks":["voordeur-grote-gebouw"],"start":"{{start:yyyy-MM-dd'T'HH:mm:sszzz}}","end":"{{start.AddHours(1):yyyy-MM-dd'T'HH:mm:sszzz}}","reason":"Opruimen na de kerstmarkt"}""";

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid(), body);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var fields = StoredFields(host.Cloud.FirestoreCalls.Single());
        Assert.AreEqual(AccessTestHost.Instant(Start), fields.GetProperty("start").GetProperty("timestampValue").GetString());
    }

    [TestMethod]
    public async Task FirestoreIsReachedWithTheServiceAccountToken()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var first = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid());
        using var second = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid());

        Assert.AreEqual(2, host.Cloud.FirestoreCalls.Count);
        foreach (var call in host.Cloud.FirestoreCalls) {
            Assert.AreEqual("Bearer service-account-token", call.Authorization);
            Assert.AreEqual($"/v1/projects/{AccessTestHost.ProjectId}/databases/(default)/documents/access-requests", call.Path);
            Assert.HasCount(20, call.DocumentId!);
        }

        Assert.AreNotEqual(host.Cloud.FirestoreCalls.First().DocumentId, host.Cloud.FirestoreCalls.Last().DocumentId);
        Assert.AreEqual(1, host.Cloud.MetadataRequests, "the token is reused until shortly before it expires");
        Assert.AreEqual("https://www.googleapis.com/auth/datastore", host.Cloud.MetadataScopes.Single());
    }

    [TestMethod]
    public async Task AnIdThatIsTakenIsReplacedByAFreshOne()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreAnswers(HttpStatusCode.Conflict);

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid());

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual(2, host.Cloud.FirestoreCalls.Count);
        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual(host.Cloud.FirestoreCalls.Last().DocumentId, created.RootElement.GetProperty("id").GetString());
        Assert.AreNotEqual(host.Cloud.FirestoreCalls.First().DocumentId, host.Cloud.FirestoreCalls.Last().DocumentId);
        Assert.AreEqual(created.RootElement.GetProperty("id").GetString(), response.Headers.Location!.OriginalString.Split('/').Last());
    }

    [TestMethod]
    public async Task ARunOfTakenIdsGivesUp()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreAnswers(HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.Conflict);

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(3, host.Cloud.FirestoreCalls.Count);
    }

    [TestMethod]
    public async Task AFirestoreErrorIsServiceUnavailableWithoutDetails()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreAnswers(HttpStatusCode.InternalServerError);

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        Assert.AreEqual(1, host.Cloud.FirestoreCalls.Count, "a failure is not retried");
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("member@scpp.nl", text);
        Assert.DoesNotContain(AccessTestHost.Reason, text);
    }

    [TestMethod]
    public async Task AnUnreachableFirestoreIsServiceUnavailable()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreFailure = new HttpRequestException("connection refused");

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [TestMethod]
    public async Task AMetadataServerThatRefusesIsServiceUnavailableAndNothingIsSent()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.MetadataStatus = HttpStatusCode.InternalServerError;

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid());

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.IsEmpty(host.Cloud.FirestoreCalls);
    }

    [TestMethod]
    public async Task AnInvalidRequestIsRefusedBeforeAnythingIsStored()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid(),
            AccessTestHost.SubmitJson(DateTimeOffset.UtcNow.AddDays(-1), TimeSpan.FromHours(2), "kort"));

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = problem.RootElement.GetProperty("errors");
        Assert.IsTrue(errors.TryGetProperty("start", out _));
        Assert.IsTrue(errors.TryGetProperty("reason", out _));
        Assert.IsFalse(errors.TryGetProperty("locks", out _));
        Assert.IsEmpty(host.Cloud.FirestoreCalls);
        Assert.AreEqual(0, host.Cloud.MetadataRequests);
    }

    [TestMethod]
    public async Task OnlyTheIdAndTheLockCountAreLogged()
    {
        await using var host = await AccessTestHost.StartAsync();
        var token = TestTokens.Create(new TokenSpec { Email = "private.person@scpp.nl", Name = "Private Person" });
        host.Cloud.FirestoreAnswers(HttpStatusCode.InternalServerError);

        using var failed = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", token);
        using var created = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", token);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        var everything = string.Join('\n', host.Sink.Events.Select(logEvent =>
            logEvent.RenderMessage() + " " + string.Join(' ', logEvent.Properties.Select(pair => $"{pair.Key}={pair.Value}")) + " " + logEvent.Exception));
        Assert.Contains("Access request ", everything);
        foreach (var secret in new[] { "private.person@scpp.nl", "Private Person", AccessTestHost.Reason, "service-account-token" }) {
            Assert.DoesNotContain(secret, everything);
        }
    }

    private static JsonElement StoredFields(FirestoreCall call) => JsonDocument.Parse(call.Body).RootElement.GetProperty("fields");
}
