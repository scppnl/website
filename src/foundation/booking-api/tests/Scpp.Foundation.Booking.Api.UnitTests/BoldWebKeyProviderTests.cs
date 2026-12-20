using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Foundation.Booking.Api.WebKeys.Bold;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BoldWebKeyProviderTests
{
    private const string Reference = "scpp-booking:11111111-1111-4111-8111-111111111111:abc";

    private static readonly WebKeyPeriod Day = new(DateTimeOffset.Parse("2099-06-04T06:00:00Z"), DateTimeOffset.Parse("2099-06-04T15:00:00Z"));

    private sealed record Harness(BoldWebKeyProvider Provider, BoldWebKeyStub Bold, CollectingLoggerProvider Log);

    private static Harness Start()
    {
        var bold = new BoldWebKeyStub();
        var log = new CollectingLoggerProvider();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddProvider(log));
        services.AddHttpClient(BoldWebKeyEndpoints.Client, client => client.BaseAddress = BoldWebKeyEndpoints.BaseAddress)
            .ConfigurePrimaryHttpMessageHandler(() => bold);
        services.AddSingleton(new BoldWebKeySettings(BoldWebKeyStub.OrganizationId, BoldWebKeyStub.LargeFrontDoor, BoldWebKeyStub.SmallFrontDoor,
            BoldWebKeyStub.BothFrontDoors, BoldWebKeyStub.Receiver, BoldCredentials.Load(BoldWebKeyStub.ApiKeyJson, "invalid")));
        services.AddSingleton<BoldClient>();
        services.AddSingleton<BoldWebKeyProvider>();
        return new(services.BuildServiceProvider().GetRequiredService<BoldWebKeyProvider>(), bold, log);
    }

    private static WebKeyRequest Request(string door = "large-front-door", string reference = Reference) => new(reference, [door], [Day]);

    [TestMethod]
    [DataRow("large-front-door", BoldWebKeyStub.LargeFrontDoor)]
    [DataRow("small-front-door", BoldWebKeyStub.SmallFrontDoor)]
    public async Task OneDoorIsOneShareOnThatDeviceForThePlaceholderReceiver(string door, long device)
    {
        var harness = Start();

        var result = await harness.Provider.IssueAsync(Request(door), CancellationToken.None);

        var share = harness.Bold.Shares.Single();
        Assert.AreEqual(share.WebKey, result.Url);
        StringAssert.StartsWith(result.Url, "https://webkey-staging.boldsmartlock.com/");
        Assert.AreEqual(device, share.Body["source"]!["deviceId"]!.GetValue<long>());
        Assert.IsNull(share.Body["source"]!["deviceGroupId"]);
        AssertShareBody(share.Body);
        Assert.AreEqual("Basic dGVzdC1rZXktaWQ6dGVzdC1rZXktc2VjcmV0", harness.Bold.Calls[0].Authorization);
    }

    [TestMethod]
    public async Task BothDoorsAreOneShareOnTheDeviceGroup()
    {
        var harness = Start();

        var result = await harness.Provider.IssueAsync(new(Reference, ["large-front-door", "small-front-door"], [Day]), CancellationToken.None);

        var share = harness.Bold.Shares.Single();
        Assert.AreEqual(share.WebKey, result.Url);
        Assert.AreEqual(BoldWebKeyStub.BothFrontDoors, share.Body["source"]!["deviceGroupId"]!.GetValue<long>());
        Assert.IsNull(share.Body["source"]!["deviceId"]);
        AssertShareBody(share.Body);
    }

    private static void AssertShareBody(JsonObject body)
    {
        Assert.AreEqual(BoldWebKeyStub.OrganizationId, body["organizationId"]!.GetValue<long>());
        Assert.AreEqual(BoldWebKeyStub.Receiver, body["receiver"]!["userId"]!.GetValue<long>());
        Assert.AreEqual("2099-06-04", body["startDate"]!.GetValue<string>());
        Assert.AreEqual("08:00:00", body["startTime"]!.GetValue<string>());
        Assert.AreEqual("2099-06-04", body["endDate"]!.GetValue<string>());
        Assert.AreEqual("17:00:00", body["endTime"]!.GetValue<string>());
        Assert.AreEqual(Reference, body["externalId"]!.GetValue<string>());
        Assert.IsTrue(body["createWebKey"]!.GetValue<bool>());
        Assert.IsFalse(body["sendNotifications"]!.GetValue<bool>());
        Assert.IsFalse(body["personalSettings"]!["notifications"]!.GetValue<bool>());
        Assert.AreEqual("WEEK", body["autoRemoveAfter"]!.GetValue<string>());
        foreach (var permission in new[] { "administrate", "remoteActivate", "assignKeyfob", "setPinCode" }) {
            Assert.IsFalse(body["permissions"]![permission]!.GetValue<bool>(), permission);
        }
    }

    [TestMethod]
    public async Task AnAnswerThatWasLostIsTakenOverWithTheLinkOfTheExistingShare()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        var lost = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        Assert.IsNull(lost.Url);
        Assert.HasCount(1, harness.Bold.Shares);

        var again = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.HasCount(1, harness.Bold.Shares);
        Assert.AreEqual(harness.Bold.Shares[0].WebKey, again.Url);
        Assert.IsNotNull(again.Url);
    }

    [TestMethod]
    public async Task ADuplicateThatIsNotListedOrHasNoLinkIsAFailure()
    {
        var harness = Start();
        harness.Bold.FailCreates(HttpStatusCode.Conflict);
        var unlisted = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        Assert.IsNull(unlisted.Url);

        // Bold says the external id exists, and the list has such a share without a link.
        var withoutLink = Start();
        withoutLink.Bold.OmitWebKey = true;
        Assert.IsNull((await withoutLink.Provider.IssueAsync(Request(), CancellationToken.None)).Url);
        Assert.IsNull((await withoutLink.Provider.IssueAsync(Request(), CancellationToken.None)).Url);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.BadRequest)]
    [DataRow(HttpStatusCode.Unauthorized)]
    [DataRow(HttpStatusCode.Forbidden)]
    [DataRow(HttpStatusCode.TooManyRequests)]
    [DataRow(HttpStatusCode.InternalServerError)]
    public async Task ARefusalIsAFailureAndTheCallIsLoggedWithoutTheKey(HttpStatusCode status)
    {
        var harness = Start();
        harness.Bold.Down = status;

        var result = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.IsNull(result.Url);
        var log = harness.Log.Text;
        StringAssert.Contains(log, "POST");
        StringAssert.Contains(log, "v2/shares");
        StringAssert.Contains(log, Reference);
        StringAssert.Contains(log, ((int)status).ToString());
        Assert.DoesNotContain(BoldWebKeyStub.Secret, log);
        Assert.DoesNotContain("Basic ", log);
    }

    [TestMethod]
    public async Task BoldBeingUnreachableOrSlowIsAFailureNotAnException()
    {
        var unreachable = Start();
        unreachable.Bold.Unreachable = true;
        Assert.IsNull((await unreachable.Provider.IssueAsync(Request(), CancellationToken.None)).Url);
        Assert.IsFalse(await unreachable.Provider.RevokeAsync(Reference, null, CancellationToken.None));

        var slow = Start();
        slow.Bold.Latency = TimeSpan.FromSeconds(30);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        Assert.IsNull((await slow.Provider.IssueAsync(Request(), timeout.Token)).Url);
        Assert.IsFalse(await slow.Provider.RevokeAsync(Reference, null, timeout.Token));
    }

    [TestMethod]
    public async Task AnAnswerWithoutALinkIsAFailure()
    {
        var harness = Start();
        harness.Bold.OmitWebKey = true;

        Assert.IsNull((await harness.Provider.IssueAsync(Request(), CancellationToken.None)).Url);
    }

    [TestMethod]
    public async Task OnlyOneUnbrokenPeriodOnKnownDoorsCanBeIssued()
    {
        var harness = Start();
        var evening = new WebKeyPeriod(DateTimeOffset.Parse("2099-06-04T15:00:00Z"), DateTimeOffset.Parse("2099-06-04T20:00:00Z"));
        var gap = new WebKeyPeriod(DateTimeOffset.Parse("2099-06-04T06:00:00Z"), DateTimeOffset.Parse("2099-06-04T10:00:00Z"));

        Assert.IsNull((await harness.Provider.IssueAsync(new(Reference, ["large-front-door"], [gap, evening]), CancellationToken.None)).Url);
        Assert.IsNull((await harness.Provider.IssueAsync(new(Reference, ["large-front-door"], []), CancellationToken.None)).Url);
        Assert.IsNull((await harness.Provider.IssueAsync(new(Reference, [], [Day]), CancellationToken.None)).Url);
        Assert.IsNull((await harness.Provider.IssueAsync(new(Reference, ["garden"], [Day]), CancellationToken.None)).Url);
        Assert.IsEmpty(harness.Bold.Calls);
    }

    [TestMethod]
    public async Task ASuccessfulCallNeverLogsTheLink()
    {
        var harness = Start();

        var result = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.IsNotNull(result.Url);
        Assert.DoesNotContain(result.Url, harness.Log.Text);
        Assert.DoesNotContain(new Uri(result.Url).AbsolutePath.Trim('/'), harness.Log.Text);
    }

    [TestMethod]
    public async Task RevokingByShareIdDeletesThatShareWithoutListing()
    {
        var harness = Start();
        var issued = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        await harness.Provider.IssueAsync(Request(reference: "other"), CancellationToken.None);
        Assert.AreEqual(harness.Bold.Shares[0].Id, issued.ShareId);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, issued.ShareId, CancellationToken.None));

        CollectionAssert.AreEqual(new[] { "other" }, harness.Bold.Shares.Select(share => share.ExternalId).ToArray());
        Assert.IsFalse(harness.Bold.Calls.Any(call => call is { Method: "GET" } && call.Path == "/v2/shares" && call.Query.Contains("userIds")));
        Assert.AreEqual($"/v2/shares/{issued.ShareId}", harness.Bold.Calls[^1].Path);
    }

    [TestMethod]
    public async Task ARevokedShareIdThatIsAlreadyGoneCountsAsRevoked()
    {
        var harness = Start();

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, 424242, CancellationToken.None));
        Assert.AreEqual("DELETE", harness.Bold.Calls.Single().Method);
    }

    [TestMethod]
    public async Task ARefusedDeleteIsNotRevoked()
    {
        var harness = Start();
        var share = harness.Bold.AddShare(Reference);
        harness.Bold.DeleteAnswer = HttpStatusCode.InternalServerError;

        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, share.Id, CancellationToken.None));
        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));
        Assert.HasCount(1, harness.Bold.Shares);
    }

    [TestMethod]
    public async Task WithoutAShareIdTheShareIsLookedUpByReferenceAndDeleted()
    {
        var harness = Start();
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        await harness.Provider.IssueAsync(Request(reference: "other"), CancellationToken.None);
        harness.Bold.AddShare(null);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));

        Assert.IsFalse(harness.Bold.Shares.Any(share => share.ExternalId == Reference));
        Assert.HasCount(2, harness.Bold.Shares);
        var list = harness.Bold.Calls.First(call => call.Method == "GET");
        StringAssert.Contains(list.Query, $"organizationId={BoldWebKeyStub.OrganizationId}");
        StringAssert.Contains(list.Query, $"userIds={BoldWebKeyStub.Receiver}");
    }

    [TestMethod]
    public async Task WithoutAShareIdAShareThatIsNotFoundIsNotRevoked()
    {
        var harness = Start();
        harness.Bold.AddShare("other");

        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));
        Assert.IsFalse(harness.Bold.Calls.Any(call => call.Method == "DELETE"));
        Assert.IsFalse(await Start().Provider.RevokeAsync(Reference, null, CancellationToken.None));
    }

    [TestMethod]
    public async Task WithoutAShareIdAListThatFailsOrOmitsExternalIdsIsNotRevoked()
    {
        var harness = Start();
        harness.Bold.AddShare(Reference);
        harness.Bold.ListsOmitExternalIds = true;
        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));
        Assert.HasCount(1, harness.Bold.Shares);

        harness.Bold.Down = HttpStatusCode.ServiceUnavailable;
        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));
    }

    [TestMethod]
    public async Task ShareNumberHundredAndOneIsFoundOnTheSecondPage()
    {
        var harness = Start();
        for (var index = 0; index < 100; index++) {
            harness.Bold.AddShare($"filler-{index}");
        }

        harness.Bold.AddShare(Reference);
        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));

        Assert.HasCount(100, harness.Bold.Shares);
        Assert.IsFalse(harness.Bold.Shares.Any(share => share.ExternalId == Reference));
    }

    [TestMethod]
    public async Task ACreatedShareReportsItsId()
    {
        var harness = Start();

        var result = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.AreEqual(harness.Bold.Shares.Single().Id, result.ShareId);
    }

    [TestMethod]
    public async Task ACreatedShareWithoutALinkStillReportsItsId()
    {
        var harness = Start();
        harness.Bold.OmitWebKey = true;

        var result = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.IsNull(result.Url);
        Assert.AreEqual(harness.Bold.Shares.Single().Id, result.ShareId);
    }

    [TestMethod]
    public async Task ARecoveredShareIsTakenOverWhenItGrantsExactlyWhatWasAsked()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        var result = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.AreEqual(harness.Bold.Shares.Single().WebKey, result.Url);
        Assert.AreEqual(harness.Bold.Shares.Single().Id, result.ShareId);
    }

    [TestMethod]
    public async Task ARecoveredShareWithShortTimesIsStillTheSameShare()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        harness.Bold.TimeLength = 5;

        Assert.IsNotNull((await harness.Provider.IssueAsync(Request(), CancellationToken.None)).Url);
    }

    [TestMethod]
    [DataRow("startTime", "09:00:00", DisplayName = "Another start")]
    [DataRow("endTime", "18:00:00", DisplayName = "Another end")]
    [DataRow("startDate", "2099-06-05", DisplayName = "Another start date")]
    [DataRow("endDate", "2099-06-05", DisplayName = "Another end date")]
    [DataRow("source", """{"deviceId":162680}""", DisplayName = "Another door")]
    [DataRow("source", """{"deviceGroupId":18913}""", DisplayName = "A group instead of the door")]
    [DataRow("receiver", """{"userId":5}""", DisplayName = "Another receiver")]
    [DataRow("schedule", """[{"dayOfWeek":"Monday","recurrence":"Weekly"}]""", DisplayName = "A schedule")]
    [DataRow("startTime", null, DisplayName = "No start time")]
    [DataRow("endDate", null, DisplayName = "No end date")]
    [DataRow("source", null, DisplayName = "No source")]
    [DataRow("receiver", null, DisplayName = "No receiver")]
    public async Task ARecoveredShareThatDiffersIsNotTakenOver(string field, string? value)
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        var body = harness.Bold.Shares.Single().Body;
        body.Remove(field);
        if (value is not null) {
            body[field] = value[0] is '{' or '[' ? JsonNode.Parse(value) : value;
        }

        var result = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.IsNull(result.Url);
        Assert.IsNull(result.ShareId);
        StringAssert.Contains(harness.Log.Text, "mismatch");
        Assert.DoesNotContain("webkey-staging", harness.Log.Text);
    }

    [TestMethod]
    public async Task ARecoveredShareWithAnEmptyScheduleIsTakenOver()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        harness.Bold.Shares.Single().Body["schedule"] = new JsonArray();

        Assert.IsNotNull((await harness.Provider.IssueAsync(Request(), CancellationToken.None)).Url);
    }

    [TestMethod]
    public async Task ARecoveredShareForBothDoorsMustBeOnTheGroup()
    {
        var harness = Start();
        var both = new WebKeyRequest(Reference, ["large-front-door", "small-front-door"], [Day]);
        harness.Bold.LoseCreateAnswers(1);
        await harness.Provider.IssueAsync(both, CancellationToken.None);
        Assert.IsNotNull((await harness.Provider.IssueAsync(both, CancellationToken.None)).Url);

        harness.Bold.Shares.Single().Body["source"] = JsonNode.Parse("""{"deviceId":162489}""");
        Assert.IsNull((await harness.Provider.IssueAsync(both, CancellationToken.None)).Url);
    }

    [TestMethod]
    [DataRow("https://webkey-staging.boldsmartlock.com/abc", true)]
    [DataRow("https://webkey.boldsmartlock.com/abc", true)]
    [DataRow("https://boldsmartlock.com/abc", true)]
    [DataRow("http://webkey.boldsmartlock.com/abc", false)]
    [DataRow("https://boldsmartlock.com.evil.example/abc", false)]
    [DataRow("https://evilboldsmartlock.com/abc", false)]
    [DataRow("https://webkey.boldsmartlock.com.example.org/abc", false)]
    [DataRow("https://keys.example.org/abc", false)]
    public void OnlyHttpsLinksOnBoldsDomainAreWebKeys(string url, bool expected) =>
        Assert.AreEqual(expected, Start().Provider.IsWebKeyUrl(new Uri(url)));
}
