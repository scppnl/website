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
    private const string BookingId = "11111111-1111-4111-8111-111111111111";
    private const string Renter = "Anne de Vries";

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
            BoldWebKeyStub.BothFrontDoors, BoldCredentials.Load(BoldWebKeyStub.ApiKeyJson, "invalid")));
        services.AddSingleton<BoldClient>();
        services.AddSingleton<BoldWebKeyProvider>();
        return new(services.BuildServiceProvider().GetRequiredService<BoldWebKeyProvider>(), bold, log);
    }

    private static WebKeyRequest Request(string door = "large-front-door", string reference = Reference, string renter = Renter) =>
        new(reference, [door], [Day], renter, BookingId);

    private static WebKeyRequest BothDoors() => new(Reference, ["large-front-door", "small-front-door"], [Day], Renter, BookingId);

    [TestMethod]
    [DataRow("large-front-door", BoldWebKeyStub.LargeFrontDoor)]
    [DataRow("small-front-door", BoldWebKeyStub.SmallFrontDoor)]
    public async Task OneDoorIsOneShareOnThatDeviceForTheUserOfTheReservation(string door, long device)
    {
        var harness = Start();

        var result = await harness.Provider.IssueAsync(Request(door), CancellationToken.None);

        var share = harness.Bold.Shares.Single();
        var user = harness.Bold.Users.Single();
        Assert.AreEqual(share.WebKey, result.Url);
        Assert.AreEqual(share.Id, result.ShareId);
        StringAssert.StartsWith(result.Url, "https://webkey-staging.boldsmartlock.com/");
        Assert.AreEqual(device, share.Body["source"]!["deviceId"]!.GetValue<long>());
        Assert.IsNull(share.Body["source"]!["deviceGroupId"]);
        Assert.AreEqual(user.Id, share.Body["receiver"]!["userId"]!.GetValue<long>());
        AssertShareBody(share.Body);
        Assert.AreEqual("Basic dGVzdC1rZXktaWQ6dGVzdC1rZXktc2VjcmV0", harness.Bold.Calls[0].Authorization);
    }

    [TestMethod]
    public async Task BothDoorsAreOneShareOnTheDeviceGroup()
    {
        var harness = Start();

        var result = await harness.Provider.IssueAsync(BothDoors(), CancellationToken.None);

        var share = harness.Bold.Shares.Single();
        Assert.AreEqual(share.WebKey, result.Url);
        Assert.AreEqual(BoldWebKeyStub.BothFrontDoors, share.Body["source"]!["deviceGroupId"]!.GetValue<long>());
        Assert.IsNull(share.Body["source"]!["deviceId"]);
        AssertShareBody(share.Body);
    }

    private static void AssertShareBody(JsonObject body)
    {
        Assert.AreEqual(BoldWebKeyStub.OrganizationId, body["organizationId"]!.GetValue<long>());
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
    public async Task TheTemporaryUserIsNamedAfterTheRenterAndHasNothingToInviteOrNotify()
    {
        var harness = Start();

        await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        var user = harness.Bold.Users.Single();
        Assert.AreEqual(Reference, user.ExternalId);
        Assert.AreEqual(BoldWebKeyStub.OrganizationId, user.Body["organizationId"]!.GetValue<long>());
        Assert.AreEqual("Anne", user.Body["firstName"]!.GetValue<string>());
        Assert.AreEqual("de Vries", user.Body["lastName"]!.GetValue<string>());
        Assert.AreEqual(Reference, user.Body["externalId"]!.GetValue<string>());
        Assert.AreEqual($"Reservering {BookingId}", user.Body["remarks"]!.GetValue<string>());
        Assert.AreEqual("WEEK", user.Body["autoRemoveAfter"]!.GetValue<string>());
        CollectionAssert.AreEquivalent(
            new[] { "organizationId", "firstName", "lastName", "externalId", "remarks", "autoRemoveAfter" },
            user.Body.Select(property => property.Key).ToArray(),
            "No e-mail address, phone number, invitation, super user or device maintenance.");
    }

    [TestMethod]
    public async Task ARenterWithOneNameHasNoLastName()
    {
        var harness = Start();

        await harness.Provider.IssueAsync(Request(renter: "Madonna"), CancellationToken.None);

        var user = harness.Bold.Users.Single();
        Assert.AreEqual("Madonna", user.Body["firstName"]!.GetValue<string>());
        Assert.IsNull(user.Body["lastName"]);
    }

    [TestMethod]
    public async Task TheRenterNameAndTheInvitationNeverReachTheLogs()
    {
        var harness = Start();
        harness.Bold.Refuse = call => call.Method == "POST" && call.Path == "/v2/users" ? HttpStatusCode.TooManyRequests : null;

        var failed = await harness.Provider.IssueAsync(Request(renter: "Zorro Secretname"), CancellationToken.None);
        Assert.IsNull(failed.Url);
        Assert.DoesNotContain("Zorro", harness.Log.Text);
        Assert.DoesNotContain("Secretname", harness.Log.Text);
        StringAssert.Contains(harness.Log.Text, Reference);
        StringAssert.Contains(harness.Log.Text, "429");

        harness.Bold.Refuse = null;
        await harness.Provider.IssueAsync(Request(renter: "Zorro Secretname"), CancellationToken.None);
        Assert.DoesNotContain("token-secret", harness.Log.Text);
        Assert.DoesNotContain("invite-secret", harness.Log.Text);
        Assert.DoesNotContain("Zorro", harness.Log.Text);
    }

    [TestMethod]
    public async Task ARetryReusesTheUserAndTakesOverTheShareThatGrantsWhatWasAsked()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        var lost = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        Assert.IsNull(lost.Url);

        var again = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.HasCount(1, harness.Bold.Users);
        Assert.HasCount(1, harness.Bold.Shares);
        Assert.AreEqual(harness.Bold.Shares[0].WebKey, again.Url);
        Assert.AreEqual(harness.Bold.Shares[0].Id, again.ShareId);
        Assert.AreEqual(1, harness.Bold.Calls.Count(call => call is { Method: "POST", Path: "/v2/users" }));
    }

    [TestMethod]
    public async Task AnExistingUserWithoutAShareGetsTheShare()
    {
        var harness = Start();
        var user = harness.Bold.AddUser(Reference);

        var result = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.IsNotNull(result.Url);
        Assert.HasCount(1, harness.Bold.Users);
        Assert.AreEqual(user.Id, harness.Bold.Shares.Single().Body["receiver"]!["userId"]!.GetValue<long>());
    }

    [TestMethod]
    public async Task TwoSharesUnderTheReferenceAreAFailure()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        harness.Bold.AddShare(Reference, harness.Bold.Users.Single().Id);

        var result = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.IsNull(result.Url);
        Assert.IsNull(result.ShareId);
        StringAssert.Contains(harness.Log.Text, "mismatch");
    }

    [TestMethod]
    public async Task TwoUsersUnderTheReferenceAreAFailure()
    {
        var harness = Start();
        harness.Bold.AddUser(Reference);
        harness.Bold.AddUser(Reference);

        Assert.IsNull((await harness.Provider.IssueAsync(Request(), CancellationToken.None)).Url);
        Assert.IsEmpty(harness.Bold.Shares);
    }

    [TestMethod]
    public async Task AListedUserWithoutAnExternalIdMakesTheLookupInconclusive()
    {
        var harness = Start();
        harness.Bold.AddUser(Reference);
        harness.Bold.UsersOmitExternalIds = true;

        Assert.IsNull((await harness.Provider.IssueAsync(Request(), CancellationToken.None)).Url);
        Assert.HasCount(1, harness.Bold.Users);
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
    public async Task ARecoveredShareWithShortTimesAndAnEmptyScheduleIsTheSameShare()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        harness.Bold.Shares.Single().Body["schedule"] = new JsonArray();
        harness.Bold.TimeLength = 5;

        Assert.IsNotNull((await harness.Provider.IssueAsync(Request(), CancellationToken.None)).Url);
    }

    [TestMethod]
    public async Task ARecoveredShareForBothDoorsMustBeOnTheGroup()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await harness.Provider.IssueAsync(BothDoors(), CancellationToken.None);
        Assert.IsNotNull((await harness.Provider.IssueAsync(BothDoors(), CancellationToken.None)).Url);

        harness.Bold.Shares.Single().Body["source"] = JsonNode.Parse("""{"deviceId":162489}""");
        Assert.IsNull((await harness.Provider.IssueAsync(BothDoors(), CancellationToken.None)).Url);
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
        StringAssert.Contains(log, "GET");
        StringAssert.Contains(log, "v2/users");
        StringAssert.Contains(log, Reference.Replace(":", "%3A"));
        StringAssert.Contains(log, ((int)status).ToString());
        Assert.DoesNotContain(BoldWebKeyStub.Secret, log);
        Assert.DoesNotContain("Basic ", log);
    }

    [TestMethod]
    public async Task ARefusedShareIsLoggedWithItsRequest()
    {
        var harness = Start();
        harness.Bold.FailCreates(HttpStatusCode.BadRequest);

        Assert.IsNull((await harness.Provider.IssueAsync(Request(), CancellationToken.None)).Url);

        StringAssert.Contains(harness.Log.Text, "POST");
        StringAssert.Contains(harness.Log.Text, "v2/shares");
        StringAssert.Contains(harness.Log.Text, Reference);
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
    public async Task ACreatedShareWithoutALinkStillReportsItsId()
    {
        var harness = Start();
        harness.Bold.OmitWebKey = true;

        var result = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.IsNull(result.Url);
        Assert.AreEqual(harness.Bold.Shares.Single().Id, result.ShareId);
    }

    [TestMethod]
    public async Task OnlyOneUnbrokenPeriodOnKnownDoorsCanBeIssuedAndNothingIsCreatedOtherwise()
    {
        var harness = Start();
        var evening = new WebKeyPeriod(DateTimeOffset.Parse("2099-06-04T15:00:00Z"), DateTimeOffset.Parse("2099-06-04T20:00:00Z"));
        var gap = new WebKeyPeriod(DateTimeOffset.Parse("2099-06-04T06:00:00Z"), DateTimeOffset.Parse("2099-06-04T10:00:00Z"));

        Assert.IsNull((await harness.Provider.IssueAsync(new(Reference, ["large-front-door"], [gap, evening], Renter, BookingId), CancellationToken.None)).Url);
        Assert.IsNull((await harness.Provider.IssueAsync(new(Reference, ["large-front-door"], [], Renter, BookingId), CancellationToken.None)).Url);
        Assert.IsNull((await harness.Provider.IssueAsync(new(Reference, [], [Day], Renter, BookingId), CancellationToken.None)).Url);
        Assert.IsNull((await harness.Provider.IssueAsync(new(Reference, ["garden"], [Day], Renter, BookingId), CancellationToken.None)).Url);
        Assert.IsEmpty(harness.Bold.Calls);
    }

    [TestMethod]
    public async Task ASuccessfulCallNeverLogsTheLink()
    {
        var harness = Start();

        var result = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.IsNotNull(result.Url);
        Assert.DoesNotContain(new Uri(result.Url).AbsolutePath.Trim('/'), harness.Log.Text);
    }

    [TestMethod]
    public async Task RevokingByShareIdDeletesThatShareAndThenTheUser()
    {
        var harness = Start();
        var issued = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        await harness.Provider.IssueAsync(Request(reference: "other"), CancellationToken.None);
        var before = harness.Bold.Calls.Count;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, issued.ShareId, CancellationToken.None));

        CollectionAssert.AreEqual(new[] { "other" }, harness.Bold.Shares.Select(share => share.ExternalId).ToArray());
        CollectionAssert.AreEqual(new[] { "other" }, harness.Bold.Users.Select(user => user.ExternalId).ToArray());
        var calls = harness.Bold.Calls.Skip(before).ToArray();
        Assert.AreEqual($"/v2/shares/{issued.ShareId}", calls[0].Path, "The share first, so that the access is gone before anything else.");
        Assert.IsFalse(calls.Any(call => call is { Method: "GET", Path: "/v2/shares" }));
        Assert.AreEqual("DELETE", calls[^1].Method);
        StringAssert.StartsWith(calls[^1].Path, "/v2/users/");
    }

    [TestMethod]
    public async Task WithoutAShareIdTheShareIsFoundThroughTheUserExternalIdAndDeleted()
    {
        var harness = Start();
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        await harness.Provider.IssueAsync(Request(reference: "other"), CancellationToken.None);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));

        CollectionAssert.AreEqual(new[] { "other" }, harness.Bold.Shares.Select(share => share.ExternalId).ToArray());
        CollectionAssert.AreEqual(new[] { "other" }, harness.Bold.Users.Select(user => user.ExternalId).ToArray());
        var list = harness.Bold.Calls.First(call => call is { Method: "GET", Path: "/v2/shares" });
        StringAssert.Contains(list.Query, $"organizationId={BoldWebKeyStub.OrganizationId}");
        StringAssert.Contains(list.Query, "userExternalId=");
    }

    [TestMethod]
    public async Task NothingUnderTheReferenceCountsAsRevoked()
    {
        var harness = Start();
        await harness.Provider.IssueAsync(Request(reference: "other"), CancellationToken.None);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));

        Assert.HasCount(1, harness.Bold.Shares);
        Assert.HasCount(1, harness.Bold.Users);
        Assert.IsFalse(harness.Bold.Calls.Any(call => call.Method == "DELETE"));
    }

    [TestMethod]
    public async Task AUserWithoutAShareIsDeletedAndCountsAsRevoked()
    {
        var harness = Start();
        harness.Bold.AddUser(Reference);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Users);
    }

    [TestMethod]
    public async Task ARevokedShareIdThatIsAlreadyGoneCountsAsRevoked()
    {
        var harness = Start();
        var user = harness.Bold.AddUser(Reference);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, 424242, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Users);
        Assert.AreEqual("DELETE", harness.Bold.Calls[0].Method);
        Assert.IsNotNull(user);
    }

    [TestMethod]
    public async Task AShareThatIsDeletedStaysRevokedWhenTheUserCannotBeDeleted()
    {
        var harness = Start();
        var issued = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        harness.Bold.Refuse = call => call.Method == "DELETE" && call.Path.StartsWith("/v2/users/", StringComparison.Ordinal)
            ? HttpStatusCode.InternalServerError : null;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, issued.ShareId, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Shares);
        Assert.HasCount(1, harness.Bold.Users);
        StringAssert.Contains(harness.Log.Text, "temporary user");
    }

    [TestMethod]
    public async Task AShareThatIsDeletedStaysRevokedWhenTheUserLookupFails()
    {
        var harness = Start();
        var issued = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        harness.Bold.Refuse = call => call is { Method: "GET", Path: "/v2/users" } ? HttpStatusCode.ServiceUnavailable : null;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, issued.ShareId, CancellationToken.None));
    }

    [TestMethod]
    public async Task ARefusedShareDeleteIsNotRevokedAndTheUserStays()
    {
        var harness = Start();
        var issued = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        harness.Bold.Refuse = call => call.Method == "DELETE" ? HttpStatusCode.InternalServerError : null;

        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, issued.ShareId, CancellationToken.None));
        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));
        Assert.HasCount(1, harness.Bold.Shares);
        Assert.HasCount(1, harness.Bold.Users);
    }

    [TestMethod]
    public async Task WhenBoldIgnoresTheFilterOnlyTheSharesOfTheReferenceAreRevoked()
    {
        var harness = Start();
        var issued = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        await harness.Provider.IssueAsync(Request(reference: "scpp-booking:other"), CancellationToken.None);
        var person = harness.Bold.AddUser(null);
        harness.Bold.AddShare("scpp-access:1234", person.Id);
        harness.Bold.IgnoresShareFilter = true;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));

        CollectionAssert.AreEquivalent(new[] { "scpp-booking:other", "scpp-access:1234" }, harness.Bold.Shares.Select(share => share.ExternalId).ToArray());
        Assert.IsFalse(harness.Bold.Shares.Any(share => share.Id == issued.ShareId));
    }

    [TestMethod]
    public async Task WhenBoldIgnoresTheFilterIssuingTakesOverOnlyItsOwnShareOrCreatesOne()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        await harness.Provider.IssueAsync(Request(reference: "scpp-booking:other"), CancellationToken.None);
        harness.Bold.AddShare("scpp-access:1234", harness.Bold.AddUser(null).Id);
        harness.Bold.IgnoresShareFilter = true;

        var again = await harness.Provider.IssueAsync(Request(), CancellationToken.None);

        Assert.IsNotNull(again.Url);
        Assert.AreEqual(harness.Bold.Shares.Single(share => share.ExternalId == Reference).Id, again.ShareId);
        Assert.HasCount(3, harness.Bold.Shares);

        var fresh = Start();
        await fresh.Provider.IssueAsync(Request(reference: "scpp-booking:other"), CancellationToken.None);
        fresh.Bold.IgnoresShareFilter = true;
        var created = await fresh.Provider.IssueAsync(Request(), CancellationToken.None);
        Assert.IsNotNull(created.Url);
        Assert.HasCount(2, fresh.Bold.Shares);
        Assert.AreEqual(Reference, fresh.Bold.Shares.Single(share => share.Id == created.ShareId).ExternalId);
    }

    [TestMethod]
    public async Task AListedShareWithoutAnExternalIdIsInconclusiveAndNothingIsDeleted()
    {
        var harness = Start();
        var issued = await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        harness.Bold.AddShare(null, harness.Bold.AddUser(null).Id);
        harness.Bold.IgnoresShareFilter = true;

        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));
        Assert.IsNull((await harness.Provider.IssueAsync(Request(), CancellationToken.None)).Url);

        Assert.HasCount(2, harness.Bold.Shares);
        Assert.IsFalse(harness.Bold.Calls.Any(call => call is { Method: "DELETE" }));
        Assert.IsNotNull(issued.Url);
    }

    [TestMethod]
    public async Task AnInconclusiveLookupIsNotRevoked()
    {
        var harness = Start();
        await harness.Provider.IssueAsync(Request(), CancellationToken.None);
        harness.Bold.Refuse = call => call is { Method: "GET", Path: "/v2/shares" } ? HttpStatusCode.ServiceUnavailable : null;

        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, null, CancellationToken.None));
        Assert.HasCount(1, harness.Bold.Shares);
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
