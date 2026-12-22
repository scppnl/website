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

    private sealed record Harness(BoldWebKeyProvider Provider, BoldWebKeyStub Bold, CollectingLoggerProvider Log, EmailTestClock Clock);

    private static Harness Start()
    {
        var bold = new BoldWebKeyStub();
        var log = new CollectingLoggerProvider();
        var clock = new EmailTestClock { Now = DateTimeOffset.Parse("2099-06-01T08:00:00Z") };
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddProvider(log));
        services.AddHttpClient(BoldWebKeyEndpoints.Client, client => client.BaseAddress = BoldWebKeyEndpoints.BaseAddress)
            .ConfigurePrimaryHttpMessageHandler(() => bold);
        services.AddSingleton(new BoldWebKeySettings(BoldWebKeyStub.OrganizationId, BoldWebKeyStub.LargeFrontDoor, BoldWebKeyStub.SmallFrontDoor,
            BoldWebKeyStub.BothFrontDoors, BoldCredentials.Load(BoldWebKeyStub.ApiKeyJson, "invalid")));
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<BoldClient>();
        services.AddSingleton<BoldWebKeyProvider>();
        return new(services.BuildServiceProvider().GetRequiredService<BoldWebKeyProvider>(), bold, log, clock);
    }

    private static async Task<WebKeyIssueResult> Issue(Harness harness, WebKeyRequest request, CancellationToken cancellationToken = default, long? knownReceiver = null)
    {
        var receiver = await harness.Provider.EnsureReceiverAsync(request, knownReceiver, cancellationToken);
        return receiver is null ? new(Url: null) : await harness.Provider.IssueAsync(request, receiver.Value, cancellationToken);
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

        var result = await Issue(harness, Request(door));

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

        var result = await Issue(harness, BothDoors());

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

        await Issue(harness, Request());

        var user = harness.Bold.Users.Single();
        Assert.AreEqual(Reference, user.ExternalId);
        Assert.AreEqual(BoldWebKeyStub.OrganizationId, user.Body["organizationId"]!.GetValue<long>());
        Assert.AreEqual("Anne", user.Body["firstName"]!.GetValue<string>());
        Assert.AreEqual("de Vries", user.Body["lastName"]!.GetValue<string>());
        Assert.AreEqual(Reference, user.Body["externalId"]!.GetValue<string>());
        Assert.AreEqual($"Reservering {BookingId}", user.Body["remarks"]!.GetValue<string>());
        Assert.AreEqual("WEEK", user.Body["autoRemoveAfter"]!.GetValue<string>());
        // The body of the request, not what Bold adds to the user it makes (an account and an invitation).
        CollectionAssert.AreEquivalent(
            new[] { "organizationId", "firstName", "lastName", "externalId", "remarks", "autoRemoveAfter" },
            JsonNode.Parse(harness.Bold.Calls.Single(call => call is { Method: "POST", Path: "/v2/users" }).Body!)!.AsObject().Select(property => property.Key).ToArray(),
            "No e-mail address, phone number, invitation, super user or device maintenance.");
    }

    [TestMethod]
    public async Task ARenterWithOneNameHasNoLastName()
    {
        var harness = Start();

        await Issue(harness, Request(renter: "Madonna"));

        var user = harness.Bold.Users.Single();
        Assert.AreEqual("Madonna", user.Body["firstName"]!.GetValue<string>());
        Assert.IsNull(user.Body["lastName"]);
    }

    [TestMethod]
    public async Task TheRenterNameAndTheInvitationNeverReachTheLogs()
    {
        var harness = Start();
        harness.Bold.Refuse = call => call.Method == "POST" && call.Path == "/v2/users" ? HttpStatusCode.TooManyRequests : null;

        var failed = await Issue(harness, Request(renter: "Zorro Secretname"));
        Assert.IsNull(failed.Url);
        Assert.DoesNotContain("Zorro", harness.Log.Text);
        Assert.DoesNotContain("Secretname", harness.Log.Text);
        StringAssert.Contains(harness.Log.Text, Reference);
        StringAssert.Contains(harness.Log.Text, "429");

        harness.Bold.Refuse = null;
        await Issue(harness, Request(renter: "Zorro Secretname"));
        Assert.DoesNotContain("token-secret", harness.Log.Text);
        Assert.DoesNotContain("invite-secret", harness.Log.Text);
        Assert.DoesNotContain("Zorro", harness.Log.Text);
    }

    [TestMethod]
    public async Task ARetryReusesTheUserAndTakesOverTheShareThatGrantsWhatWasAsked()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        var lost = await Issue(harness, Request());
        Assert.IsNull(lost.Url);

        var again = await Issue(harness, Request());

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
        var user = harness.Bold.AddTemporaryUser(Reference, BookingId);

        var result = await Issue(harness, Request());

        Assert.IsNotNull(result.Url);
        Assert.HasCount(1, harness.Bold.Users);
        Assert.AreEqual(user.Id, harness.Bold.Shares.Single().Body["receiver"]!["userId"]!.GetValue<long>());
    }

    [TestMethod]
    public async Task TwoSharesUnderTheReferenceAreAFailure()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await Issue(harness, Request());
        harness.Bold.AddShare(Reference, harness.Bold.Users.Single().Id);

        var result = await Issue(harness, Request());

        Assert.IsNull(result.Url);
        Assert.IsNull(result.ShareId);
        StringAssert.Contains(harness.Log.Text, "mismatch");
    }

    [TestMethod]
    public async Task TwoUsersUnderTheReferenceAreAFailureAndNeitherIsDeletedWhenRevoking()
    {
        var harness = Start();
        harness.Bold.AddTemporaryUser(Reference, BookingId);
        harness.Bold.AddTemporaryUser(Reference, BookingId);

        Assert.IsNull((await Issue(harness, Request())).Url);
        Assert.IsEmpty(harness.Bold.Shares);

        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, BookingId, null, null, CancellationToken.None), "Nothing can be told to be absent.");
        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, 424242, null, CancellationToken.None), "The share by its id decides.");
        Assert.HasCount(2, harness.Bold.Users);
        StringAssert.Contains(harness.Log.Text, "ambiguous");
        Assert.IsFalse(harness.Bold.Calls.Any(call => call.Method == "DELETE" && call.Path.StartsWith("/v2/users/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task TwoUsersAndAShareFoundThroughTheReferenceDeleteTheShareButNoUser()
    {
        var harness = Start();
        var first = harness.Bold.AddTemporaryUser(Reference, BookingId);
        harness.Bold.AddTemporaryUser(Reference, BookingId);
        harness.Bold.AddShare(Reference, first.Id);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, null, null, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Shares);
        Assert.HasCount(2, harness.Bold.Users);
    }

    [TestMethod]
    public async Task OnlyTheSavedUserIsDeleted()
    {
        var harness = Start();
        var ours = harness.Bold.AddTemporaryUser(Reference, BookingId);
        harness.Bold.AddTemporaryUser(Reference, BookingId);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, null, ours.Id, CancellationToken.None));

        Assert.AreEqual(1, harness.Bold.Users.Count);
        Assert.AreNotEqual(ours.Id, harness.Bold.Users.Single().Id);
    }

    [TestMethod]
    public async Task ASavedUserIsFoundByIdEvenWhenItsExternalIdWasChanged()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        var request = Request();
        var receiver = await harness.Provider.EnsureReceiverAsync(request, null, CancellationToken.None);
        Assert.IsNull((await harness.Provider.IssueAsync(request, receiver!.Value, CancellationToken.None)).Url);
        harness.Bold.RenameUser(receiver.Value, "changed-in-the-portal");

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, null, receiver, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Shares);
        Assert.HasCount(1, harness.Bold.Users, "A user whose external id was changed is no longer known to be ours: Bold removes it by itself.");
    }

    [TestMethod]
    public async Task ASavedUserIsReusedWithoutALookupAndTheShareIsTakenOverThroughIt()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        var request = Request();
        var receiver = await harness.Provider.EnsureReceiverAsync(request, null, CancellationToken.None);
        await harness.Provider.IssueAsync(request, receiver!.Value, CancellationToken.None);
        harness.Bold.RenameUser(receiver.Value, "changed-in-the-portal");

        var again = await Issue(harness, request, knownReceiver: receiver);

        Assert.IsNotNull(again.Url);
        Assert.HasCount(1, harness.Bold.Users);
        Assert.HasCount(1, harness.Bold.Shares);
    }

    [TestMethod]
    [DataRow(1, "Week")]
    [DataRow(7, "Week")]
    [DataRow(8, "Month")]
    [DataRow(28, "Month")]
    [DataRow(29, "Year")]
    [DataRow(300, "Year")]
    public void TheUserOutlastsTheRentalByTheSmallestValueThatCoversIt(int days, string expected)
    {
        var now = DateTimeOffset.Parse("2099-06-01T08:00:00Z");

        Assert.AreEqual(expected, BoldAutoRemoveAfterExtensions.CoveringRentalEnd(now.AddDays(days), now).ToString());
    }

    [TestMethod]
    [DataRow("2099-06-04T15:00:00Z", "WEEK")]
    [DataRow("2099-06-20T15:00:00Z", "MONTH")]
    [DataRow("2099-09-20T15:00:00Z", "YEAR")]
    public async Task TheUserOfAnAdvanceBookingIsSetToLiveLongEnoughAndTheShareKeepsAWeek(string end, string expected)
    {
        var harness = Start();
        var endsAt = DateTimeOffset.Parse(end);
        var request = new WebKeyRequest(Reference, ["large-front-door"], [new(endsAt.AddHours(-9), endsAt)], Renter, BookingId);

        await Issue(harness, request);

        Assert.AreEqual(expected, harness.Bold.Users.Single().Body["autoRemoveAfter"]!.GetValue<string>());
        Assert.AreEqual("WEEK", harness.Bold.Shares.Single().Body["autoRemoveAfter"]!.GetValue<string>());
    }

    [TestMethod]
    [DataRow("account", """{"id":5,"firstName":"Hidden","lastName":"Person"}""", DisplayName = "A linked account")]
    [DataRow("emailAddress", "anne@example.org", DisplayName = "An e-mail address")]
    [DataRow("phoneNumber", "+31612345678", DisplayName = "A phone number")]
    [DataRow("superUser", "true", DisplayName = "A super user")]
    [DataRow("remarks", "Iets anders", DisplayName = "Other remarks")]
    [DataRow("remarks", null, DisplayName = "No remarks")]
    public async Task AUserThatIsNoLongerTheTemporaryUserIsNotReusedAndNothingIsMade(string field, string? value)
    {
        var harness = Start();
        var user = harness.Bold.AddTemporaryUser(Reference, BookingId);
        user.Body.Remove(field);
        if (value is not null) {
            user.Body[field] = value[0] is '{' || value is "true" ? JsonNode.Parse(value) : value;
        }

        var result = await Issue(harness, Request());

        Assert.IsNull(result.Url);
        Assert.IsEmpty(harness.Bold.Shares);
        Assert.HasCount(1, harness.Bold.Users);
        StringAssert.Contains(harness.Log.Text, "mismatch");
    }

    [TestMethod]
    public async Task AUserWithEmptyContactDetailsAndANullAccountIsStillTheTemporaryUser()
    {
        var harness = Start();
        var user = harness.Bold.AddTemporaryUser(Reference, BookingId);
        user.Body["emailAddress"] = "";
        user.Body["phoneNumber"] = "";
        user.Body["superUser"] = false;
        user.Body["account"] = null;

        Assert.IsNotNull((await Issue(harness, Request())).Url);
    }

    [TestMethod]
    public async Task ARefusedUserCarriesNeitherTheNameNorItsAnswerIntoTheLog()
    {
        var harness = Start();
        harness.Bold.EchoesRefusedRequests = true;
        harness.Bold.Refuse = call => call is { Method: "POST", Path: "/v2/users" } ? HttpStatusCode.BadRequest : null;

        var result = await Issue(harness, Request(renter: "Zorro Secretname"));

        Assert.IsNull(result.Url);
        Assert.DoesNotContain("Zorro", harness.Log.Text);
        Assert.DoesNotContain("Secretname", harness.Log.Text);
        StringAssert.Contains(harness.Log.Text, "400");
        StringAssert.Contains(harness.Log.Text, "ValidationError");
    }

    [TestMethod]
    public async Task AListedUserWithoutAnExternalIdMakesTheLookupInconclusive()
    {
        var harness = Start();
        harness.Bold.AddUser(Reference);
        harness.Bold.UsersOmitExternalIds = true;

        Assert.IsNull((await Issue(harness, Request())).Url);
        Assert.HasCount(1, harness.Bold.Users);
    }

    [TestMethod]
    [DataRow("startTime", "09:00:00", DisplayName = "Another start")]
    [DataRow("endTime", "18:00:00", DisplayName = "Another end")]
    [DataRow("startDate", "2099-06-05", DisplayName = "Another start date")]
    [DataRow("endDate", "2099-06-05", DisplayName = "Another end date")]
    [DataRow("source", """{"deviceId":162680}""", DisplayName = "Another door")]
    [DataRow("source", """{"deviceGroupId":1891}""", DisplayName = "A group instead of the door")]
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
        await Issue(harness, Request());
        var body = harness.Bold.Shares.Single().Body;
        body.Remove(field);
        if (value is not null) {
            body[field] = value[0] is '{' or '[' ? JsonNode.Parse(value) : value;
        }

        var result = await Issue(harness, Request());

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
        await Issue(harness, Request());
        harness.Bold.Shares.Single().Body["schedule"] = new JsonArray();
        harness.Bold.TimeLength = 5;

        Assert.IsNotNull((await Issue(harness, Request())).Url);
    }

    [TestMethod]
    public async Task ARecoveredShareForBothDoorsMustBeOnTheGroup()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await Issue(harness, BothDoors());
        Assert.IsNotNull((await Issue(harness, BothDoors())).Url);

        harness.Bold.Shares.Single().Body["source"] = JsonNode.Parse("""{"deviceId":162489}""");
        Assert.IsNull((await Issue(harness, BothDoors())).Url);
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

        var result = await Issue(harness, Request());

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

        Assert.IsNull((await Issue(harness, Request())).Url);

        StringAssert.Contains(harness.Log.Text, "POST");
        StringAssert.Contains(harness.Log.Text, "v2/shares");
        StringAssert.Contains(harness.Log.Text, Reference);
    }

    [TestMethod]
    public async Task BoldBeingUnreachableOrSlowIsAFailureNotAnException()
    {
        var unreachable = Start();
        unreachable.Bold.Unreachable = true;
        Assert.IsNull((await Issue(unreachable, Request())).Url);
        Assert.IsFalse(await unreachable.Provider.RevokeAsync(Reference, BookingId, null, null, CancellationToken.None));

        var slow = Start();
        slow.Bold.Latency = TimeSpan.FromSeconds(30);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        Assert.IsNull((await Issue(slow, Request(), timeout.Token)).Url);
        Assert.IsFalse(await slow.Provider.RevokeAsync(Reference, BookingId, null, null, timeout.Token));
    }

    [TestMethod]
    public async Task ACreatedShareWithoutALinkStillReportsItsId()
    {
        var harness = Start();
        harness.Bold.OmitWebKey = true;

        var result = await Issue(harness, Request());

        Assert.IsNull(result.Url);
        Assert.AreEqual(harness.Bold.Shares.Single().Id, result.ShareId);
    }

    [TestMethod]
    public async Task OnlyOneUnbrokenPeriodOnKnownDoorsCanBeIssuedAndNothingIsCreatedOtherwise()
    {
        var harness = Start();
        var evening = new WebKeyPeriod(DateTimeOffset.Parse("2099-06-04T15:00:00Z"), DateTimeOffset.Parse("2099-06-04T20:00:00Z"));
        var gap = new WebKeyPeriod(DateTimeOffset.Parse("2099-06-04T06:00:00Z"), DateTimeOffset.Parse("2099-06-04T10:00:00Z"));

        Assert.IsNull((await Issue(harness, new(Reference, ["large-front-door"], [gap, evening], Renter, BookingId))).Url);
        Assert.IsNull((await Issue(harness, new(Reference, ["large-front-door"], [], Renter, BookingId))).Url);
        Assert.IsNull((await Issue(harness, new(Reference, [], [Day], Renter, BookingId))).Url);
        Assert.IsNull((await Issue(harness, new(Reference, ["garden"], [Day], Renter, BookingId))).Url);
        Assert.IsEmpty(harness.Bold.Calls);
    }

    [TestMethod]
    public async Task ASuccessfulCallNeverLogsTheLink()
    {
        var harness = Start();

        var result = await Issue(harness, Request());
        await Issue(harness, Request());

        Assert.IsNotNull(result.Url);
        Assert.DoesNotContain(new Uri(result.Url).AbsolutePath.Trim('/'), harness.Log.Text);
    }

    [TestMethod]
    public async Task RevokingByShareIdDeletesThatShareAndThenTheUser()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        await Issue(harness, Request(reference: "other"));
        var before = harness.Bold.Calls.Count;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, null, CancellationToken.None));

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
        await Issue(harness, Request());
        await Issue(harness, Request(reference: "other"));
        var before = harness.Bold.Calls.Count;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, null, null, CancellationToken.None));

        CollectionAssert.AreEqual(new[] { "other" }, harness.Bold.Shares.Select(share => share.ExternalId).ToArray());
        CollectionAssert.AreEqual(new[] { "other" }, harness.Bold.Users.Select(user => user.ExternalId).ToArray());
        var list = harness.Bold.Calls.Skip(before).First(call => call is { Method: "GET", Path: "/v2/shares" });
        StringAssert.Contains(list.Query, $"organizationId={BoldWebKeyStub.OrganizationId}");
        StringAssert.Contains(list.Query, "userExternalId=");
    }

    [TestMethod]
    public async Task NothingUnderTheReferenceCountsAsRevoked()
    {
        var harness = Start();
        await Issue(harness, Request(reference: "other"));

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, null, null, CancellationToken.None));

        Assert.HasCount(1, harness.Bold.Shares);
        Assert.HasCount(1, harness.Bold.Users);
        Assert.IsFalse(harness.Bold.Calls.Any(call => call.Method == "DELETE"));
    }

    [TestMethod]
    public async Task AUserWithoutAShareIsDeletedAndCountsAsRevoked()
    {
        var harness = Start();
        harness.Bold.AddTemporaryUser(Reference, BookingId);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, null, null, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Users);
        StringAssert.Contains(harness.Log.Text, "UserLookup=reference");
        Assert.DoesNotContain("UserLookup=saved-id", harness.Log.Text);
    }

    [TestMethod]
    public async Task ARevokedShareIdThatIsAlreadyGoneCountsAsRevoked()
    {
        var harness = Start();
        var user = harness.Bold.AddTemporaryUser(Reference, BookingId);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, 424242, null, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Users);
        Assert.AreEqual("DELETE", harness.Bold.Calls[0].Method);
        Assert.IsNotNull(user);
    }

    [TestMethod]
    [DataRow("account", """{"id":5,"firstName":"Hidden","lastName":"Person"}""", DisplayName = "A linked account")]
    [DataRow("emailAddress", "anne@example.org", DisplayName = "An e-mail address")]
    [DataRow("phoneNumber", "+31612345678", DisplayName = "A phone number")]
    [DataRow("superUser", "true", DisplayName = "A super user")]
    [DataRow("remarks", "Iets anders", DisplayName = "Other remarks")]
    public async Task AUserThatIsNoLongerTheTemporaryUserIsNotDeletedButTheShareIs(string field, string value)
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        user.Body[field] = value[0] is '{' || value is "true" ? JsonNode.Parse(value) : value;

        // By the saved id, and by the reference.
        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));
        Assert.HasCount(1, harness.Bold.Users);
        Assert.IsEmpty(harness.Bold.Shares);
        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, null, CancellationToken.None));
        Assert.HasCount(1, harness.Bold.Users);
        Assert.IsFalse(harness.Bold.Calls.Any(call => call.Method == "DELETE" && call.Path.StartsWith("/v2/users/", StringComparison.Ordinal)));
        StringAssert.Contains(harness.Log.Text, "mismatch");
        Assert.DoesNotContain("Hidden", harness.Log.Text);
        Assert.DoesNotContain("fake-invite-token", harness.Log.Text);
    }

    [TestMethod]
    public async Task AMismatchLogsTheNamesOfTheFailingChecksButNoValues()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        user.Body["remarks"] = "Geheime opmerking";
        user.Body["account"] = JsonNode.Parse("""{"id":5,"firstName":"Hidden","lastName":"Person"}""");

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));

        var log = harness.Log.Text;
        StringAssert.Contains(log, "mismatch");
        StringAssert.Contains(log, "failed checks remarks, account");
        StringAssert.Contains(log, "account Object with keys id, firstName, lastName, invitation Object");
        StringAssert.Contains(log, "external id matches True");
        StringAssert.Contains(log, "remarks match False");
        StringAssert.Contains(log, "saved-id");
        StringAssert.Contains(log, $"user {user.Id}");
        Assert.DoesNotContain("Anne", log);
        Assert.DoesNotContain(Renter, log);
        Assert.DoesNotContain("Geheime", log);
        Assert.DoesNotContain("Hidden", log);
        Assert.DoesNotContain("Person", log);
        Assert.DoesNotContain("fake-invite-token", log);
        Assert.DoesNotContain("invite.boldsmartlock.com", log);
    }

    [TestMethod]
    public async Task AnUnknownFieldOfAUserIsLoggedByNameOnly()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        user.Body["remarks"] = "Iets anders";
        harness.Bold.AddUnknownUserField(user.Id, "remark", "Zeer geheim");

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));

        StringAssert.Contains(harness.Log.Text, "other fields firstName, remark,");
        Assert.DoesNotContain("Zeer geheim", harness.Log.Text);
        Assert.DoesNotContain("Iets anders", harness.Log.Text);
    }

    [TestMethod]
    public async Task ASavedUserThatBoldDoesNotKnowIsLoggedAsNotFoundAndNoUserIsDeleted()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id + 1000, CancellationToken.None));

        StringAssert.Contains(harness.Log.Text, "not-found");
        StringAssert.Contains(harness.Log.Text, $"{user.Id + 1000}");
        Assert.HasCount(1, harness.Bold.Users);
        Assert.IsFalse(harness.Bold.Calls.Any(call => call.Method == "DELETE" && call.Path.StartsWith("/v2/users/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ADeletedUserIsLoggedAsAcceptedByBold()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));

        StringAssert.Contains(harness.Log.Text, $"Bold accepted the deletion of temporary user {user.Id}");
        StringAssert.Contains(harness.Log.Text, "Deleting the temporary user of reservation");
        Assert.DoesNotContain(Renter, harness.Log.Text);
        Assert.DoesNotContain("Anne", harness.Log.Text);
    }

    [TestMethod]
    public async Task ADeleteThatBoldAnswersWithNotFoundIsLoggedAsAlreadyGoneAndStillRevoked()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        harness.Bold.Refuse = call => call.Method == "DELETE" && call.Path.StartsWith("/v2/users/", StringComparison.Ordinal)
            ? HttpStatusCode.NotFound : null;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));

        Assert.DoesNotContain("Bold accepted the deletion", harness.Log.Text);
        StringAssert.Contains(harness.Log.Text, $"Bold no longer knew temporary user {user.Id}");
        StringAssert.Contains(harness.Log.Text, "already-gone");
    }

    [TestMethod]
    [DataRow(true, "Null", DisplayName = "An explicit null account")]
    [DataRow(false, "missing", DisplayName = "No account field")]
    public async Task AMismatchLogsTheKindOfAnAccountThatWasNullOrLeftOut(bool explicitNull, string kind)
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        user.Body["remarks"] = "Iets anders";
        if (explicitNull) {
            user.Body["account"] = null;
        } else {
            user.Body.Remove("account");
        }

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));

        StringAssert.Contains(harness.Log.Text, $"account {kind} with keys");
        StringAssert.Contains(harness.Log.Text, $"AccountKind={kind}");
        StringAssert.Contains(harness.Log.Text, "failed checks remarks,");
        Assert.DoesNotContain("failed checks remarks, account", harness.Log.Text);
        Assert.HasCount(1, harness.Bold.Users);
    }

    [TestMethod]
    public async Task AUserWithAnExplicitNullAccountIsStillDeleted()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        user.Body["account"] = null;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Users);
        StringAssert.Contains(harness.Log.Text, "Bold accepted the deletion");
    }

    [TestMethod]
    [DataRow(true, DisplayName = "By the saved id")]
    [DataRow(false, DisplayName = "By the reference")]
    public async Task AUserAsBoldMakesItWithAnIdOnlyAccountAndAnOpenInvitationIsDeleted(bool bySavedId)
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        Assert.IsInstanceOfType<JsonObject>(user.Body["account"]);
        Assert.IsInstanceOfType<JsonObject>(user.Body["invitation"]);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, bySavedId ? user.Id : null, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Users);
        StringAssert.Contains(harness.Log.Text, $"Bold accepted the deletion of temporary user {user.Id}");
        Assert.DoesNotContain("mismatch", harness.Log.Text);
        Assert.DoesNotContain("fake-invite-token", harness.Log.Text);
        Assert.DoesNotContain("invite.boldsmartlock.com", harness.Log.Text);
    }

    [TestMethod]
    public async Task AUserAsBoldMakesItIsReusedByTheReferenceWithoutMakingASecondOne()
    {
        var harness = Start();
        var first = await harness.Provider.EnsureReceiverAsync(Request(), null, CancellationToken.None);

        var second = await harness.Provider.EnsureReceiverAsync(Request(), null, CancellationToken.None);

        Assert.IsNotNull(first);
        Assert.AreEqual(first, second);
        Assert.AreEqual(1, harness.Bold.Calls.Count(call => call is { Method: "POST", Path: "/v2/users" }));
        Assert.DoesNotContain("mismatch", harness.Log.Text);
    }

    [TestMethod]
    public async Task AnExpiredInvitationOnAnIdOnlyAccountIsStillTheTemporaryUser()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        user.Body["invitation"]!["isExpired"] = true;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Users);
    }

    [TestMethod]
    [DataRow("""{"id":5,"firstName":"Hidden"}""", DisplayName = "A first name")]
    [DataRow("""{"id":5,"lastName":"Person"}""", DisplayName = "A last name")]
    public async Task AnAccountWithANameIsAPersonAndTheUserIsNeitherDeletedNorReused(string account)
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        user.Body["account"] = JsonNode.Parse(account);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));
        Assert.IsNull(await harness.Provider.EnsureReceiverAsync(Request(), null, CancellationToken.None));

        Assert.HasCount(1, harness.Bold.Users);
        StringAssert.Contains(harness.Log.Text, "failed checks account, fields");
        Assert.DoesNotContain("Hidden", harness.Log.Text);
        Assert.DoesNotContain("Person", harness.Log.Text);
        Assert.DoesNotContain("fake-invite-token", harness.Log.Text);
    }

    [TestMethod]
    [DataRow(true, "Null", DisplayName = "An invitation that is null")]
    [DataRow(false, "missing", DisplayName = "An invitation that is left out")]
    public async Task AnInvitationThatIsGoneMeansAPersonAcceptedItAndTheUserIsNeitherDeletedNorReused(bool explicitNull, string kind)
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        if (explicitNull) {
            user.Body["invitation"] = null;
        } else {
            user.Body.Remove("invitation");
        }

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));
        Assert.IsNull(await harness.Provider.EnsureReceiverAsync(Request(), null, CancellationToken.None));

        Assert.HasCount(1, harness.Bold.Users);
        StringAssert.Contains(harness.Log.Text, "failed checks invitation, fields");
        StringAssert.Contains(harness.Log.Text, $"invitation {kind},");
        StringAssert.Contains(harness.Log.Text, "account Object with keys id,");
        StringAssert.Contains(harness.Log.Text, "fields present externalId, remarks, account, other fields");
        Assert.DoesNotContain("fake-invite-token", harness.Log.Text);
        Assert.DoesNotContain("invite.boldsmartlock.com", harness.Log.Text);
    }

    [TestMethod]
    [DataRow("invitation", "false", DisplayName = "A boolean invitation")]
    [DataRow("invitation", "true", DisplayName = "A true invitation")]
    [DataRow("invitation", "\"text\"", DisplayName = "A text invitation")]
    [DataRow("invitation", "1", DisplayName = "A number invitation")]
    [DataRow("invitation", "[]", DisplayName = "An array invitation")]
    [DataRow("account", "\"text\"", DisplayName = "A text account")]
    [DataRow("account", "5", DisplayName = "A number account")]
    [DataRow("account", "[]", DisplayName = "An array account")]
    [DataRow("account", "true", DisplayName = "A boolean account")]
    [DataRow("account", "false", DisplayName = "A false account")]
    public async Task AnUnexpectedJsonTypeIsTreatedAsAPersonSoTheUserIsNeitherDeletedNorReused(string field, string json)
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        user.Body[field] = JsonNode.Parse(json);
        var postsBefore = harness.Bold.Calls.Count(call => call is { Method: "POST", Path: "/v2/users" });

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));
        Assert.IsNull(await harness.Provider.EnsureReceiverAsync(Request(), null, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Shares);
        Assert.HasCount(1, harness.Bold.Users);
        Assert.IsFalse(harness.Bold.Calls.Any(call => call.Method == "DELETE" && call.Path.StartsWith("/v2/users/", StringComparison.Ordinal)));
        Assert.AreEqual(postsBefore, harness.Bold.Calls.Count(call => call is { Method: "POST", Path: "/v2/users" }));
        StringAssert.Contains(harness.Log.Text, $"failed checks {field}, fields");
        Assert.DoesNotContain("fake-invite-token", harness.Log.Text);
    }

    [TestMethod]
    public async Task APresentFieldIsListedEvenWhenItFailsTheOwnershipCheck()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();
        user.Body["invitation"] = JsonNode.Parse("false");

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));

        StringAssert.Contains(harness.Log.Text, "fields present externalId, remarks, account, invitation, other fields");
    }

    [TestMethod]
    public async Task AMatchingSavedUserIsDeletedAndAUserThatIsAlreadyGoneIsFine()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        var user = harness.Bold.Users.Single();

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None));
        Assert.IsEmpty(harness.Bold.Users);

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, user.Id, CancellationToken.None), "A 404 is gone.");
        Assert.DoesNotContain("could not delete", harness.Log.Text);
    }

    [TestMethod]
    public async Task AShareThatIsDeletedStaysRevokedWhenTheUserCannotBeDeleted()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        harness.Bold.Refuse = call => call.Method == "DELETE" && call.Path.StartsWith("/v2/users/", StringComparison.Ordinal)
            ? HttpStatusCode.InternalServerError : null;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, null, CancellationToken.None));

        Assert.IsEmpty(harness.Bold.Shares);
        Assert.HasCount(1, harness.Bold.Users);
        StringAssert.Contains(harness.Log.Text, "temporary user");
    }

    [TestMethod]
    public async Task AShareThatIsDeletedStaysRevokedWhenTheUserLookupFails()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        harness.Bold.Refuse = call => call is { Method: "GET", Path: "/v2/users" } ? HttpStatusCode.ServiceUnavailable : null;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, null, CancellationToken.None));
    }

    [TestMethod]
    public async Task ARefusedShareDeleteIsNotRevokedAndTheUserStays()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        harness.Bold.Refuse = call => call.Method == "DELETE" ? HttpStatusCode.InternalServerError : null;

        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, BookingId, issued.ShareId, null, CancellationToken.None));
        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, BookingId, null, null, CancellationToken.None));
        Assert.HasCount(1, harness.Bold.Shares);
        Assert.HasCount(1, harness.Bold.Users);
    }

    [TestMethod]
    public async Task WhenBoldIgnoresTheFilterOnlyTheSharesOfTheReferenceAreRevoked()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        await Issue(harness, Request(reference: "scpp-booking:other"));
        var person = harness.Bold.AddUser(null);
        harness.Bold.AddShare("scpp-access:1234", person.Id);
        harness.Bold.IgnoresShareFilter = true;

        Assert.IsTrue(await harness.Provider.RevokeAsync(Reference, BookingId, null, null, CancellationToken.None));

        CollectionAssert.AreEquivalent(new[] { "scpp-booking:other", "scpp-access:1234" }, harness.Bold.Shares.Select(share => share.ExternalId).ToArray());
        Assert.IsFalse(harness.Bold.Shares.Any(share => share.Id == issued.ShareId));
    }

    [TestMethod]
    public async Task WhenBoldIgnoresTheFilterIssuingTakesOverOnlyItsOwnShareOrCreatesOne()
    {
        var harness = Start();
        harness.Bold.LoseCreateAnswers(1);
        await Issue(harness, Request());
        await Issue(harness, Request(reference: "scpp-booking:other"));
        harness.Bold.AddShare("scpp-access:1234", harness.Bold.AddUser(null).Id);
        harness.Bold.IgnoresShareFilter = true;

        var again = await Issue(harness, Request());

        Assert.IsNotNull(again.Url);
        Assert.AreEqual(harness.Bold.Shares.Single(share => share.ExternalId == Reference).Id, again.ShareId);
        Assert.HasCount(3, harness.Bold.Shares);

        var fresh = Start();
        await Issue(fresh, Request(reference: "scpp-booking:other"));
        fresh.Bold.IgnoresShareFilter = true;
        var created = await Issue(fresh, Request());
        Assert.IsNotNull(created.Url);
        Assert.HasCount(2, fresh.Bold.Shares);
        Assert.AreEqual(Reference, fresh.Bold.Shares.Single(share => share.Id == created.ShareId).ExternalId);
    }

    [TestMethod]
    public async Task AListedShareWithoutAnExternalIdIsInconclusiveAndNothingIsDeleted()
    {
        var harness = Start();
        var issued = await Issue(harness, Request());
        harness.Bold.AddShare(null, harness.Bold.AddUser(null).Id);
        harness.Bold.IgnoresShareFilter = true;

        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, BookingId, null, null, CancellationToken.None));
        Assert.IsNull((await Issue(harness, Request())).Url);

        Assert.HasCount(2, harness.Bold.Shares);
        Assert.IsFalse(harness.Bold.Calls.Any(call => call is { Method: "DELETE" }));
        Assert.IsNotNull(issued.Url);
    }

    [TestMethod]
    public async Task AnInconclusiveLookupIsNotRevoked()
    {
        var harness = Start();
        await Issue(harness, Request());
        harness.Bold.Refuse = call => call is { Method: "GET", Path: "/v2/shares" } ? HttpStatusCode.ServiceUnavailable : null;

        Assert.IsFalse(await harness.Provider.RevokeAsync(Reference, BookingId, null, null, CancellationToken.None));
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
