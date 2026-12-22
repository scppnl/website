using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BookingWebKeyTests
{
    private const string Id = ManagementApi.FirstId;

    [TestMethod]
    [DataRow("beide", "large-front-door,small-front-door")]
    [DataRow("klein", "small-front-door")]
    [DataRow("groot", "large-front-door")]
    public async Task CompletionIssuesOneKeyAndEmailsTheSameUrl(string building, string doors)
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved, dayparts: ["ochtend", "middag"], building: building);

        using var completed = await api.SetStatusAsync(Id, "completed", "Tot dan");
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        Assert.AreEqual("completed", api.StoredStatus(Id));
        var issued = bold.Issues.Single();
        CollectionAssert.AreEqual(doors.Split(','), issued.Doors.ToArray());
        var period = issued.Periods.Single();
        Assert.AreEqual(TimeSpan.FromHours(9), period.End - period.Start);

        using var detail = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Karin());
        Assert.IsTrue(detail.Headers.CacheControl?.NoStore);
        var key = (await ManagementApi.DataAsync(detail)).GetProperty("webKey");
        var url = key.GetProperty("url").GetString()!;
        Assert.AreEqual("sent", key.GetProperty("emailStatus").GetString());
        var email = api.Renter.Sent.Single();
        Assert.AreEqual(url, email.WebKeyUrl);
        var text = RenterEmailMessage.Text(email, "04-06-2099");
        StringAssert.Contains(text, url);
        StringAssert.Contains(text, "08.00–17.00");
        StringAssert.Contains(text, "Tot dan");

        using var repeat = await api.SetStatusAsync(Id, "completed", "Tot dan", notify: true);
        Assert.AreEqual(HttpStatusCode.OK, repeat.StatusCode);
        Assert.HasCount(1, bold.Issues);
        Assert.HasCount(1, api.Renter.Sent);

        using var list = await api.SendAsync(HttpMethod.Get, "/bookings", token: TestTokens.Karin());
        Assert.DoesNotContain(url, await list.Content.ReadAsStringAsync());
        Assert.DoesNotContain(url, api.Stored(Id).ToJsonString());
        Assert.DoesNotContain(url, await completed.Content.ReadAsStringAsync());

        using var denied = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Valid());
        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.DoesNotContain(url, await denied.Content.ReadAsStringAsync());
    }

    [TestMethod]
    [DataRow(false, DisplayName = "The provider answers without a link")]
    [DataRow(true, DisplayName = "The provider throws")]
    public async Task AProviderFailureMarksTheKeyFailedAndAManagerRetrySucceeds(bool throws)
    {
        var bold = new BookingWebKeyProviderStub { Fail = !throws, Throw = throws };
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var completed = await api.SetStatusAsync(Id, "completed", notify: true);
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        Assert.AreEqual("completed", api.StoredStatus(Id));
        Assert.AreEqual("failed", (await ManagementApi.DataAsync(completed)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsEmpty(api.Renter.Sent);

        // It is tried once: another change does not try it again, a manager does.
        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", EditJson(guests: 12), Id);
        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        Assert.HasCount(1, bold.Issues);

        bold.Fail = false;
        bold.Throw = false;
        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual(HttpStatusCode.OK, retry.StatusCode);
        var key = (await ManagementApi.DataAsync(retry)).GetProperty("webKey");
        Assert.AreEqual("ready", key.GetProperty("status").GetString());
        Assert.AreEqual("sent", key.GetProperty("emailStatus").GetString());
        Assert.HasCount(2, bold.Issues);
        Assert.AreEqual(bold.Issues[0].Reference, bold.Issues[1].Reference);
        Assert.HasCount(1, api.Renter.Sent);
    }

    [TestMethod]
    public async Task TheKeyReferenceIsShortEnoughForBoldAndDiffersBetweenReissues()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var completed = await api.SetStatusAsync(Id, "completed");
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        var first = bold.Issues.Single().Reference;
        Assert.MatchesRegex($"^scpp-booking:{Id}:[0-9a-f]{{6}}$", first);
        Assert.IsLessThanOrEqualTo(WebKeyReference.MaxLength, first.Length);

        // Changing the access revokes the old share and issues a new one under a reference of its own.
        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", EditJson(guests: 10, building: "klein"), Id);
        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        Assert.HasCount(2, bold.Issues);
        var second = bold.Issues[1].Reference;
        Assert.MatchesRegex($"^scpp-booking:{Id}:[0-9a-f]{{6}}$", second);
        Assert.AreNotEqual(first, second);
        Assert.AreEqual(first, bold.Revocations.Single());
    }

    [TestMethod]
    public void TheKeyReferenceOfALowercaseUuidIsAtMostTheLengthBoldAccepts()
    {
        var references = Enumerable.Range(0, 50).Select(_ => WebKeyReference.New(Id)).ToArray();

        Assert.IsTrue(references.All(reference => reference.Length <= WebKeyReference.MaxLength));
        Assert.IsGreaterThan(1, references.Distinct().Count());
    }

    [TestMethod]
    public async Task ALinkThatCannotBeDecryptedLeavesTheMailForReview()
    {
        var protection = new WebKeyProtectionStub { FailDecryption = true };
        await using var api = await ManagementApi.StartAsync(new BookingWebKeyProviderStub(), protection: protection);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var completed = await api.SetStatusAsync(Id, "completed");
        var key = (await ManagementApi.DataAsync(completed)).GetProperty("webKey");
        Assert.AreEqual("ready", key.GetProperty("status").GetString());
        Assert.AreEqual("review", key.GetProperty("emailStatus").GetString());
        Assert.IsEmpty(api.Renter.Sent);
    }

    [TestMethod]
    public async Task APendingKeyOfADeadRequestShowsAsFailedAndARetryRecovers()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Completed, webKey: Key(status: "pending", claimUntil: Past));

        Assert.AreEqual(("failed", "pending"), await ShownAsync(api, Id));
        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual(HttpStatusCode.OK, retry.StatusCode);
        Assert.AreEqual(("ready", "sent"), await ShownAsync(api, Id));
        Assert.HasCount(1, bold.Issues);
    }

    [TestMethod]
    public async Task ARevokingKeyOfADeadRequestShowsAsRevocationFailedAndARetryRevokes()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Cancelled, webKey: Key(status: "revoking", claimUntil: Past) with { DesiredReference = null });

        Assert.AreEqual(("revocation-failed", "pending"), await ShownAsync(api, Id));
        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual(HttpStatusCode.OK, retry.StatusCode);
        Assert.AreEqual("scpp-booking:test", bold.Revocations.Single());
        Assert.AreEqual("revoked", (await ShownAsync(api, Id)).Status);
    }

    [TestMethod]
    public async Task AMailOfADeadRequestShowsAsReviewAndAManagerCanSendItAgain()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        var url = "https://keys.example.org/abc";
        await api.SeedAsync(Id, BookingStatus.Completed, webKey: Key(status: "ready", claimUntil: Past) with
        {
            EmailStatus = "sending", EncryptedUrl = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(url)),
        });

        Assert.AreEqual(("ready", "review"), await ShownAsync(api, Id));
        using var send = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key/email", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual(HttpStatusCode.OK, send.StatusCode);
        Assert.AreEqual(("ready", "sent"), await ShownAsync(api, Id));
        Assert.AreEqual(url, api.Renter.Sent.Single().WebKeyUrl);
        Assert.IsEmpty(bold.Issues);
    }

    [TestMethod]
    public async Task AKeyThatIsBeingWorkedOnShowsAsStoredAndRefusesChanges()
    {
        await using var api = await ManagementApi.StartAsync(new BookingWebKeyProviderStub());
        await api.SeedAsync(Id, BookingStatus.Completed, webKey: Key(status: "pending", claimUntil: DateTimeOffset.UtcNow.AddSeconds(25)));

        Assert.AreEqual(("pending", "pending"), await ShownAsync(api, Id));
        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual(HttpStatusCode.Conflict, retry.StatusCode);
    }

    [TestMethod]
    public async Task AProviderThatTakesTooLongFailsTheKeyAndTheCallStillAnswers()
    {
        var bold = new BookingWebKeyProviderStub { WaitBeforeIssuing = () => Task.Delay(Timeout.Infinite) };
        var budgets = new WebKeyBudgets(TimeSpan.FromSeconds(4), TimeSpan.FromMilliseconds(300), TimeSpan.Zero, TimeSpan.FromMilliseconds(500));
        await using var api = await ManagementApi.StartAsync(bold, budgets: budgets);
        await api.SeedAsync(Id, BookingStatus.Approved);

        var started = DateTimeOffset.UtcNow;
        using var completed = await api.SetStatusAsync(Id, "completed", notify: true);
        Assert.IsLessThan(TimeSpan.FromSeconds(3), DateTimeOffset.UtcNow - started);
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        Assert.AreEqual("completed", api.StoredStatus(Id));
        Assert.AreEqual("failed", (await ManagementApi.DataAsync(completed)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsEmpty(api.Renter.Sent);

        // The next call has a budget of its own.
        bold.WaitBeforeIssuing = null;
        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual("sent", (await ManagementApi.DataAsync(retry)).GetProperty("webKey").GetProperty("emailStatus").GetString());
    }

    [TestMethod]
    public async Task WithTooLittleTimeLeftTheMailStaysPendingAndAManagerSendsIt()
    {
        var bold = new BookingWebKeyProviderStub { WaitBeforeIssuing = () => Task.Delay(1500) };
        var budgets = new WebKeyBudgets(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(3.5), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(0.5));
        await using var api = await ManagementApi.StartAsync(bold, budgets: budgets);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var completed = await api.SetStatusAsync(Id, "completed", notify: true);
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        var key = (await ManagementApi.DataAsync(completed)).GetProperty("webKey");
        Assert.AreEqual("ready", key.GetProperty("status").GetString());
        Assert.AreEqual("pending", key.GetProperty("emailStatus").GetString());
        Assert.IsEmpty(api.Renter.Sent);

        bold.WaitBeforeIssuing = null;
        using var send = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key/email", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual("sent", (await ManagementApi.DataAsync(send)).GetProperty("webKey").GetProperty("emailStatus").GetString());
        Assert.HasCount(1, api.Renter.Sent);
        Assert.HasCount(1, bold.Issues);
    }

    [TestMethod]
    public async Task TheShareIdIsKeptUntilRevocationSucceedsAndPassedToTheProvider()
    {
        var bold = new BookingWebKeyProviderStub { FailRevocation = true };
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);
        using var completed = await api.SetStatusAsync(Id, "completed");
        Assert.AreEqual(7001, StoredKey(api)["providerShareId"]!.GetValue<long>());

        using var cancelled = await api.SetStatusAsync(Id, "cancelled");
        Assert.AreEqual("revocation-failed", (await ManagementApi.DataAsync(cancelled)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.AreEqual(7001, StoredKey(api)["providerShareId"]!.GetValue<long>());

        bold.FailRevocation = false;
        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual("revoked", (await ManagementApi.DataAsync(retry)).GetProperty("webKey").GetProperty("status").GetString());
        CollectionAssert.AreEqual(new long?[] { 7001, 7001 }, bold.RevokedShareIds.ToArray());
        Assert.IsNull(StoredKey(api)["providerShareId"]);
    }

    [TestMethod]
    public async Task AnAbandonedKeyIsNotRetriedByAnEditOfSomethingElse()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Completed, webKey: Key(status: "pending", claimUntil: Past));

        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", EditJson(guests: 12), Id);

        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        Assert.IsEmpty(bold.Issues);
        Assert.IsEmpty(api.Renter.Sent);
        Assert.AreEqual(("failed", "pending"), await ShownAsync(api, Id));
    }

    [TestMethod]
    public async Task AnAbandonedRevocationIsNotRetriedByAnEditOfSomethingElse()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Completed, webKey: Key(status: "revoking", claimUntil: Past) with { DesiredReference = "scpp-booking:new" });

        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", EditJson(guests: 12), Id);

        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        Assert.IsEmpty(bold.Revocations);
        Assert.AreEqual("revocation-failed", (await ShownAsync(api, Id)).Status);
    }

    [TestMethod]
    public async Task EditingAccessWithWebKeysOffClearsTheUsableKeyAndKeepsWhatIsToBeRevoked()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);
        using var completed = await api.SetStatusAsync(Id, "completed");
        var reference = bold.Issues.Single().Reference;
        Configure(api, "false");

        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", EditJson(guests: 10, building: "klein"), Id);

        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        var stored = StoredKey(api);
        Assert.IsNull(stored["desiredReference"]);
        Assert.IsNull(stored["encryptedUrl"]);
        Assert.IsNull(stored["periods"]);
        Assert.AreEqual(reference, stored["providerReference"]!.GetValue<string>());
        Assert.AreEqual(7001, stored["providerShareId"]!.GetValue<long>());
        Assert.AreEqual("revoking", stored["status"]!.GetValue<string>());
        Assert.AreEqual("none", stored["emailStatus"]!.GetValue<string>());
        Assert.IsEmpty(bold.Revocations);

        Configure(api, "true");
        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual(HttpStatusCode.OK, retry.StatusCode);
        Assert.AreEqual(reference, bold.Revocations.Single());
        Assert.HasCount(2, bold.Issues);
        CollectionAssert.AreEqual(new[] { "small-front-door" }, bold.Issues[1].Doors.ToArray());
        Assert.AreEqual(("ready", "sent"), await ShownAsync(api, Id));
    }

    [TestMethod]
    public async Task AnOutstandingRevocationIsShownAndRetriedAfterTheReplacementPeriodEnded()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        var key = Key(status: "revocation-failed", claimUntil: Past) with
        {
            ProviderReference = "scpp-booking:old", ProviderShareId = 41, DesiredReference = "scpp-booking:new",
            ClaimUntil = null, Periods = [new(DateTimeOffset.Parse("2026-12-01T06:00:00Z"), DateTimeOffset.Parse("2026-12-01T10:00:00Z"))],
        };
        await api.SeedAsync(Id, BookingStatus.Completed, date: "2026-12-01", webKey: key);
        Assert.AreEqual("revocation-failed", (await ShownAsync(api, Id)).Status);

        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));

        Assert.AreEqual(HttpStatusCode.OK, retry.StatusCode);
        Assert.AreEqual("scpp-booking:old", bold.Revocations.Single());
        Assert.AreEqual(41L, bold.RevokedShareIds.Single());
        Assert.IsEmpty(bold.Issues);
        Assert.AreEqual("expired", (await ShownAsync(api, Id)).Status);
    }

    [TestMethod]
    public async Task AnOutstandingRevocationOfADeadRequestAndOfALiveClaimAreShownAsSuch()
    {
        await using var api = await ManagementApi.StartAsync(new BookingWebKeyProviderStub());
        var key = Key(status: "pending", claimUntil: Past) with { ProviderReference = "scpp-booking:old", DesiredReference = "scpp-booking:new" };
        await api.SeedAsync(Id, BookingStatus.Completed, webKey: key);
        await api.SeedAsync(ManagementApi.SecondId, BookingStatus.Completed, dayparts: ["avond"],
            webKey: key with { Status = "revoking", ClaimUntil = DateTimeOffset.UtcNow.AddSeconds(25) });

        Assert.AreEqual("revocation-failed", (await ShownAsync(api, Id)).Status);
        Assert.AreEqual("revoking", (await ShownAsync(api, ManagementApi.SecondId)).Status);
    }

    [TestMethod]
    public async Task SlowMailAndASlowStoreStillAnswerWithinTheBudget()
    {
        var bold = new BookingWebKeyProviderStub();
        var budgets = new WebKeyBudgets(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(0.2), TimeSpan.FromSeconds(1));
        await using var api = await ManagementApi.StartAsync(bold, budgets: budgets);
        await api.SeedAsync(Id, BookingStatus.Approved);
        api.Renter.WaitBeforeSending = () => Task.Delay(Timeout.Infinite);
        api.Firestore.CommitLatency = body => body.Contains("review", StringComparison.Ordinal) ? TimeSpan.FromSeconds(30) : TimeSpan.Zero;

        var started = DateTimeOffset.UtcNow;
        using var completed = await api.SetStatusAsync(Id, "completed");

        Assert.IsLessThan(TimeSpan.FromSeconds(4.5), DateTimeOffset.UtcNow - started);
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        Assert.AreEqual("completed", api.StoredStatus(Id));
        var key = (await ManagementApi.DataAsync(completed)).GetProperty("webKey");
        Assert.AreEqual("ready", key.GetProperty("status").GetString());
        Assert.AreNotEqual("sent", key.GetProperty("emailStatus").GetString());
    }

    [TestMethod]
    public async Task ASlowConflictCheckDoesNotHoldBackTheAnswer()
    {
        var budgets = new WebKeyBudgets(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(0.2), TimeSpan.FromSeconds(0.5));
        await using var api = await ManagementApi.StartAsync(new BookingWebKeyProviderStub(), budgets: budgets);
        await api.SeedAsync(Id, BookingStatus.Approved);
        api.Firestore.QueryLatency = body => body.Contains("access-requests", StringComparison.Ordinal) ? TimeSpan.FromSeconds(30) : TimeSpan.Zero;

        var started = DateTimeOffset.UtcNow;
        using var completed = await api.SetStatusAsync(Id, "completed");

        Assert.IsLessThan(TimeSpan.FromSeconds(4), DateTimeOffset.UtcNow - started);
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        Assert.IsTrue((await ManagementApi.DataAsync(completed)).GetProperty("accessConflictsUnavailable").GetBoolean());
    }

    [TestMethod]
    public async Task TheReceiverIsSavedAndPassedOnToRevokingAndToARetry()
    {
        var bold = new BookingWebKeyProviderStub { Fail = true };
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);
        using var completed = await api.SetStatusAsync(Id, "completed");
        var receiver = StoredKey(api)["providerUserId"]!.GetValue<long>();
        Assert.AreEqual("failed", (await ShownAsync(api, Id)).Status);

        bold.Fail = false;
        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        CollectionAssert.AreEqual(new long?[] { null, receiver }, bold.KnownReceivers.ToArray(), "A saved receiver is used as it is.");

        using var cancelled = await api.SetStatusAsync(Id, "cancelled");
        CollectionAssert.AreEqual(new long?[] { receiver }, bold.RevokedReceiverIds.ToArray());
        Assert.IsNull(StoredKey(api)["providerUserId"]);
        Assert.AreEqual("revoked", (await ManagementApi.DataAsync(cancelled)).GetProperty("webKey").GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task AReceiverThatCannotBeMadeFailsTheKeyWithoutIssuing()
    {
        var bold = new BookingWebKeyProviderStub { FailReceiver = true };
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var completed = await api.SetStatusAsync(Id, "completed", notify: true);

        Assert.AreEqual("failed", (await ManagementApi.DataAsync(completed)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsEmpty(bold.Issues);
        Assert.IsEmpty(api.Renter.Sent);
    }

    [TestMethod]
    public async Task ASlowRevocationFollowedByASlowCancellationMailStillAnswersWithinTheBudget()
    {
        var bold = new BookingWebKeyProviderStub();
        var budgets = new WebKeyBudgets(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1));
        await using var api = await ManagementApi.StartAsync(bold, budgets: budgets);
        await api.SeedAsync(Id, BookingStatus.Approved);
        using var completed = await api.SetStatusAsync(Id, "completed");
        bold.WaitBeforeRevoking = () => Task.Delay(800);
        api.Renter.WaitBeforeSending = () => Task.Delay(Timeout.Infinite);
        var mailsBefore = api.Renter.Sent.Count;

        var started = DateTimeOffset.UtcNow;
        using var cancelled = await api.SetStatusAsync(Id, "cancelled", notify: true);

        Assert.IsLessThan(TimeSpan.FromSeconds(3.5), DateTimeOffset.UtcNow - started);
        Assert.AreEqual(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.AreEqual("cancelled", api.StoredStatus(Id));
        Assert.HasCount(mailsBefore + 1, api.Renter.Sent, "The mail was tried, and cut off.");
        var data = await ManagementApi.DataAsync(cancelled);
        Assert.IsFalse(data.GetProperty("statusChange").GetProperty("notified").GetBoolean());
        Assert.AreEqual("revoked", data.GetProperty("webKey").GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task WithTooLittleTimeLeftAfterTheRevocationTheCancellationMailIsNotTried()
    {
        var bold = new BookingWebKeyProviderStub();
        var budgets = new WebKeyBudgets(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1));
        await using var api = await ManagementApi.StartAsync(bold, budgets: budgets);
        await api.SeedAsync(Id, BookingStatus.Approved);
        using var completed = await api.SetStatusAsync(Id, "completed");
        bold.WaitBeforeRevoking = () => Task.Delay(1600);
        var mailsBefore = api.Renter.Sent.Count;

        using var cancelled = await api.SetStatusAsync(Id, "cancelled", notify: true);

        Assert.AreEqual(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.HasCount(mailsBefore, api.Renter.Sent);
        Assert.IsFalse((await ManagementApi.DataAsync(cancelled)).GetProperty("statusChange").GetProperty("notified").GetBoolean());
    }

    [TestMethod]
    [DataRow(false, DisplayName = "No provider is registered")]
    [DataRow(true, DisplayName = "The switch is off")]
    public async Task WithWebKeysOffACompletedBuildingReservationIsListedAsDisabled(bool withProvider)
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(withProvider ? bold : null);
        if (withProvider) {
            Configure(api, "false");
        }

        await api.SeedAsync(Id, BookingStatus.Completed);

        using var list = await api.SendAsync(HttpMethod.Get, "/bookings", token: TestTokens.Karin());
        var listed = (await ManagementApi.DataAsync(list)).EnumerateArray().Single(item => item.GetProperty("id").GetString() == Id);
        AssertDisabled(listed.GetProperty("webKey"));
        using var detail = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Karin());
        var key = (await ManagementApi.DataAsync(detail)).GetProperty("webKey");
        AssertDisabled(key);
        Assert.IsFalse(key.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String);
        Assert.IsEmpty(bold.Issues);
    }

    [TestMethod]
    public async Task WithWebKeysOffOnlyACompletedBuildingReservationWithTimeLeftShowsAKey()
    {
        await using var api = await ManagementApi.StartAsync();
        await api.SeedAsync(Id, BookingStatus.Completed, building: "terrein");
        await api.SeedAsync(ManagementApi.SecondId, BookingStatus.Requested);
        const string thirdId = "33333333-3333-4333-8333-333333333333";
        await api.SeedAsync(thirdId, BookingStatus.Completed, date: "2026-12-01");

        using var list = await api.SendAsync(HttpMethod.Get, "/bookings", token: TestTokens.Karin());
        var items = (await ManagementApi.DataAsync(list)).EnumerateArray().ToDictionary(item => item.GetProperty("id").GetString()!);
        foreach (var id in new[] { Id, ManagementApi.SecondId, thirdId }) {
            Assert.IsFalse(items[id].TryGetProperty("webKey", out var key) && key.ValueKind == JsonValueKind.Object, id);
        }

        foreach (var id in new[] { Id, ManagementApi.SecondId, thirdId }) {
            using var detail = await api.SendAsync(HttpMethod.Get, $"/bookings/{id}", token: TestTokens.Karin());
            var data = await ManagementApi.DataAsync(detail);
            Assert.IsFalse(data.TryGetProperty("webKey", out var key) && key.ValueKind == JsonValueKind.Object, id);
        }
    }

    private static void AssertDisabled(JsonElement key)
    {
        Assert.IsFalse(key.GetProperty("enabled").GetBoolean());
        Assert.AreEqual("disabled", key.GetProperty("status").GetString());
        Assert.AreEqual("none", key.GetProperty("emailStatus").GetString());
    }

    private static JsonObject StoredKey(ManagementApi api, string id = Id) =>
        JsonNode.Parse(api.Stored(id)["webKey"]!["stringValue"]!.GetValue<string>())!.AsObject();

    private static void Configure(ManagementApi api, string enabled) =>
        api.Services.GetRequiredService<IConfiguration>()["Booking:WebKeys:Enabled"] = enabled;

    private static readonly DateTimeOffset Past = DateTimeOffset.UtcNow.AddMinutes(-5);

    private static WebKeyRecord Key(string status, DateTimeOffset claimUntil) => new()
    {
        DesiredReference = "scpp-booking:test",
        ProviderReference = "scpp-booking:test",
        Status = status,
        ClaimUntil = claimUntil,
        Periods = [new(DateTimeOffset.Parse("2099-06-04T06:00:00Z"), DateTimeOffset.Parse("2099-06-04T10:00:00Z"))],
    };

    [TestMethod]
    public async Task AReplacementReferenceNeverRepeatsTheActiveOneSoTheOldKeyIsRevokedBeforeTheNewOneIsIssued()
    {
        var bold = new BookingWebKeyProviderStub();
        var suffixes = new QueuedWebKeySuffixes("abc123", "abc123", "def456");
        await using var api = await ManagementApi.StartAsync(bold, suffixes: suffixes);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var completed = await api.SetStatusAsync(Id, "completed");
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        var first = bold.Issues.Single().Reference;
        Assert.AreEqual($"scpp-booking:{Id}:abc123", first);

        // The first draw repeats the active suffix and is discarded.
        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", EditJson(guests: 10, building: "klein"), Id);
        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        var second = bold.Issues[1].Reference;
        Assert.AreEqual($"scpp-booking:{Id}:def456", second);
        Assert.AreNotEqual(first, second);
        CollectionAssert.AreEqual(new[] { $"issue:{first}", $"revoke:{first}", $"issue:{second}" }, bold.Calls);
        Assert.AreEqual("ready", (await ShownAsync(api, Id)).Status);
    }

    private static async Task<(string Status, string EmailStatus)> ShownAsync(ManagementApi api, string id)
    {
        using var detail = await api.SendAsync(HttpMethod.Get, $"/bookings/{id}", token: TestTokens.Karin());
        var key = (await ManagementApi.DataAsync(detail)).GetProperty("webKey");
        return (key.GetProperty("status").GetString()!, key.GetProperty("emailStatus").GetString()!);
    }

    private static string EditJson(int guests, string building = "groot") => $$"""
        {"name":"Anne de Vries","email":"anne@example.org","building":"{{building}}","groupType":"family","date":"2099-06-04","dayparts":["ochtend"],"guests":{{guests}}}
        """;

    [TestMethod]
    public async Task EmailRetryUsesTheExistingKeyAndCancellationHidesItWhenRevocationFails()
    {
        var bold = new BookingWebKeyProviderStub { FailRevocation = true };
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);
        api.Renter.Accepted = false;
        using var completed = await api.SetStatusAsync(Id, "completed");
        Assert.AreEqual("review", (await ManagementApi.DataAsync(completed)).GetProperty("webKey").GetProperty("emailStatus").GetString());

        api.Renter.Accepted = true;
        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key/email", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual(HttpStatusCode.OK, retry.StatusCode);
        Assert.HasCount(1, bold.Issues);
        Assert.AreEqual(api.Renter.Sent[0].WebKeyUrl, api.Renter.Sent[1].WebKeyUrl);

        using var cancelled = await api.SetStatusAsync(Id, "cancelled");
        Assert.AreEqual(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.AreEqual(bold.Issues.Single().Reference, bold.Revocations.Single());
        using var detail = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Karin());
        var key = (await ManagementApi.DataAsync(detail)).GetProperty("webKey");
        Assert.AreEqual("revocation-failed", key.GetProperty("status").GetString());
        Assert.IsFalse(key.TryGetProperty("url", out _));
    }

    [TestMethod]
    public async Task ConcurrentCompletionDoesNotIssueOrSendTwice()
    {
        var issued = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bold = new BookingWebKeyProviderStub { WaitBeforeIssuing = () => { issued.SetResult(); return release.Task; } };
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);

        var first = api.SetStatusAsync(Id, "completed");
        try {
            await issued.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using var second = await api.SetStatusAsync(Id, "completed", notify: true);
            Assert.AreEqual(HttpStatusCode.Conflict, second.StatusCode);
            Assert.AreEqual("web-key-busy", await ManagementApi.ErrorCodeAsync(second));
            Assert.IsEmpty(api.Renter.Sent);
        } finally {
            release.TrySetResult();
            using var completed = await first;
            Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        }

        Assert.HasCount(1, bold.Issues);
        Assert.HasCount(1, api.Renter.Sent);
    }

    [TestMethod]
    public async Task ReplacingARenterRevokesBeforeIssuingAndEmailsTheNewAddress()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);
        using var completed = await api.SetStatusAsync(Id, "completed", "Bericht voor de eerste huurder");

        bold.WaitBeforeIssuing = () => {
            Assert.AreEqual(bold.Issues[0].Reference, bold.Revocations.Single());
            return Task.CompletedTask;
        };
        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", """
            {"name":"Nieuwe Huurder","email":"nieuw@example.org","building":"klein","groupType":"family","date":"2099-06-04","dayparts":["ochtend"],"guests":10}
            """, Id);
        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        Assert.HasCount(2, bold.Issues);
        Assert.AreNotEqual(bold.Issues[0].Reference, bold.Issues[1].Reference);
        Assert.AreEqual("nieuw@example.org", api.Renter.Sent[1].Booking.Renter.Email);
        Assert.AreNotEqual(api.Renter.Sent[0].WebKeyUrl, api.Renter.Sent[1].WebKeyUrl);
        Assert.AreEqual("", api.Renter.Sent[1].Comment);
    }

    [TestMethod]
    public async Task ExistingCompletedReservationsWaitForAManagerToIssueTheKey()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Completed);

        using var detail = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Karin());
        Assert.AreEqual("missing", (await ManagementApi.DataAsync(detail)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsEmpty(bold.Issues);
        using var issue = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual(HttpStatusCode.OK, issue.StatusCode);
        Assert.HasCount(1, bold.Issues);
        Assert.HasCount(1, api.Renter.Sent);
    }

    [TestMethod]
    public async Task ApprovingIssuesTheKeyForPreviewAndCompletingMailsThatSameKey()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Requested);

        using var approved = await api.SetStatusAsync(Id, "approved", "Welkom", notify: true);
        Assert.AreEqual(HttpStatusCode.OK, approved.StatusCode);
        Assert.AreEqual("approved", api.StoredStatus(Id));
        Assert.HasCount(1, bold.Issues);
        Assert.AreEqual(("ready", "none"), await ShownAsync(api, Id));
        var approval = api.Renter.Sent.Single();
        Assert.IsNull(approval.WebKeyUrl, "The approval mail is the usual one, without the link.");

        using var detail = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Karin());
        var url = (await ManagementApi.DataAsync(detail)).GetProperty("webKey").GetProperty("url").GetString()!;
        StringAssert.StartsWith(url, "https://keys.example.org/");

        using var email = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key/email", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual(HttpStatusCode.Conflict, email.StatusCode);
        Assert.AreEqual("web-key-not-available", await ManagementApi.ErrorCodeAsync(email));
        Assert.HasCount(1, api.Renter.Sent);

        using var completed = await api.SetStatusAsync(Id, "completed", "Tot dan", notify: true);
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        Assert.HasCount(1, bold.Issues, "Completing keeps the key that was previewed.");
        Assert.IsEmpty(bold.Revocations);
        Assert.AreEqual(("ready", "sent"), await ShownAsync(api, Id));
        Assert.HasCount(2, api.Renter.Sent);
        Assert.AreEqual(url, api.Renter.Sent[1].WebKeyUrl);
        StringAssert.Contains(RenterEmailMessage.Text(api.Renter.Sent[1], "04-06-2099"), "Tot dan");
    }

    [TestMethod]
    public async Task ApprovingWithoutNotifyIssuesTheKeyAndMailsNothing()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Requested);

        using var approved = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.OK, approved.StatusCode);
        Assert.HasCount(1, bold.Issues);
        Assert.IsEmpty(api.Renter.Sent);
        Assert.AreEqual(("ready", "none"), await ShownAsync(api, Id));
    }

    [TestMethod]
    public async Task AKeyThatFailedOnApprovalIsIssuedAgainAndMailedWhenCompleting()
    {
        var bold = new BookingWebKeyProviderStub { Fail = true };
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Requested);
        using var approved = await api.SetStatusAsync(Id, "approved");
        Assert.AreEqual(("failed", "none"), await ShownAsync(api, Id));

        bold.Fail = false;
        using var completed = await api.SetStatusAsync(Id, "completed", notify: true);

        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        Assert.HasCount(2, bold.Issues);
        Assert.AreEqual(bold.Issues[0].Reference, bold.Issues[1].Reference);
        Assert.AreEqual(("ready", "sent"), await ShownAsync(api, Id));
        Assert.IsNotNull(api.Renter.Sent.Single().WebKeyUrl);
    }

    [TestMethod]
    public async Task AnApprovedReservationWithoutAKeyGetsOneWhenCompletedAndCanGetOneEarlier()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);
        await api.SeedAsync(ManagementApi.SecondId, BookingStatus.Approved);

        using var detail = await api.SendAsync(HttpMethod.Get, $"/bookings/{Id}", token: TestTokens.Karin());
        Assert.AreEqual("missing", (await ManagementApi.DataAsync(detail)).GetProperty("webKey").GetProperty("status").GetString());

        using var created = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual(HttpStatusCode.OK, created.StatusCode);
        Assert.AreEqual(("ready", "none"), await ShownAsync(api, Id));
        Assert.IsEmpty(api.Renter.Sent);

        using var completed = await api.SetStatusAsync(ManagementApi.SecondId, "completed");
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        Assert.HasCount(2, bold.Issues);
        Assert.AreEqual(("ready", "sent"), await ShownAsync(api, ManagementApi.SecondId));
        Assert.HasCount(1, api.Renter.Sent);
    }

    [TestMethod]
    [DataRow("cancelled", DisplayName = "Cancelling an approved reservation")]
    [DataRow("requested", DisplayName = "Undoing the approval")]
    public async Task TheKeyOfAnApprovedReservationIsRevokedWhenItIsNoLongerHeld(string target)
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Requested);
        using var approved = await api.SetStatusAsync(Id, "approved");
        var reference = bold.Issues.Single().Reference;

        using var moved = await api.SetStatusAsync(Id, target);

        Assert.AreEqual(HttpStatusCode.OK, moved.StatusCode);
        Assert.AreEqual(reference, bold.Revocations.Single());
        Assert.AreEqual("revoked", (await ShownAsync(api, Id)).Status);
        Assert.IsEmpty(api.Renter.Sent);
    }

    [TestMethod]
    public async Task UndoingACompletionKeepsTheKeyAndCompletingAgainMailsItAgain()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);
        using var completed = await api.SetStatusAsync(Id, "completed");

        using var undone = await api.SetStatusAsync(Id, "approved");

        Assert.AreEqual(HttpStatusCode.OK, undone.StatusCode);
        Assert.IsEmpty(bold.Revocations);
        Assert.AreEqual(("ready", "sent"), await ShownAsync(api, Id));
        Assert.HasCount(1, api.Renter.Sent);

        using var again = await api.SetStatusAsync(Id, "completed");
        Assert.AreEqual(HttpStatusCode.OK, again.StatusCode);
        Assert.HasCount(1, bold.Issues);
        Assert.HasCount(2, api.Renter.Sent);
        Assert.AreEqual(api.Renter.Sent[0].WebKeyUrl, api.Renter.Sent[1].WebKeyUrl);
    }

    [TestMethod]
    public async Task EditingAccessOfAnApprovedReservationIssuesANewKeyWithoutMailingIt()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Requested);
        using var approved = await api.SetStatusAsync(Id, "approved");
        var first = bold.Issues.Single().Reference;

        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", EditJson(guests: 10, building: "klein"), Id);

        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        Assert.HasCount(2, bold.Issues);
        Assert.AreEqual(first, bold.Revocations.Single());
        Assert.AreEqual(("ready", "none"), await ShownAsync(api, Id));
        Assert.IsEmpty(api.Renter.Sent);
    }

    [TestMethod]
    public async Task EditingAnApprovedReservationWithoutAKeyDoesNotMakeOne()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", EditJson(guests: 10, building: "klein"), Id);

        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        Assert.IsEmpty(bold.Issues);
    }

    [TestMethod]
    public async Task CompletingAgainAfterAFailedKeyOfTheEarlierCompletionIssuesAndMailsOnceTheProviderRecovered()
    {
        var bold = new BookingWebKeyProviderStub { Fail = true };
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Requested);
        (await api.SetStatusAsync(Id, "approved")).Dispose();
        (await api.SetStatusAsync(Id, "completed")).Dispose();
        Assert.AreEqual(("failed", "pending"), await ShownAsync(api, Id));
        (await api.SetStatusAsync(Id, "approved")).Dispose();
        Assert.AreEqual(("failed", "pending"), await ShownAsync(api, Id));

        bold.Fail = false;
        using var again = await api.SetStatusAsync(Id, "completed");

        Assert.AreEqual(HttpStatusCode.OK, again.StatusCode);
        Assert.AreEqual(("ready", "sent"), await ShownAsync(api, Id));
        Assert.HasCount(3, bold.Issues);
        Assert.IsNotNull(api.Renter.Sent.Single().WebKeyUrl);
    }

    [TestMethod]
    public async Task CompletingAgainSendsAMailThatTheEarlierCompletionLeftPending()
    {
        var bold = new BookingWebKeyProviderStub { WaitBeforeIssuing = () => Task.Delay(1500) };
        var budgets = new WebKeyBudgets(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(3.5), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(0.5));
        await using var api = await ManagementApi.StartAsync(bold, budgets: budgets);
        await api.SeedAsync(Id, BookingStatus.Approved);
        (await api.SetStatusAsync(Id, "completed")).Dispose();
        Assert.AreEqual(("ready", "pending"), await ShownAsync(api, Id));
        (await api.SetStatusAsync(Id, "approved")).Dispose();
        Assert.AreEqual(("ready", "pending"), await ShownAsync(api, Id));

        bold.WaitBeforeIssuing = null;
        using var again = await api.SetStatusAsync(Id, "completed");

        Assert.AreEqual(HttpStatusCode.OK, again.StatusCode);
        Assert.AreEqual(("ready", "sent"), await ShownAsync(api, Id));
        Assert.HasCount(1, api.Renter.Sent);
        Assert.HasCount(1, bold.Issues);
    }

    [TestMethod]
    public async Task AnEditOfSomethingElseStillDoesNotProcessWhatACompletionLeftPending()
    {
        var bold = new BookingWebKeyProviderStub { Fail = true };
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Requested);
        (await api.SetStatusAsync(Id, "approved")).Dispose();
        (await api.SetStatusAsync(Id, "completed")).Dispose();
        (await api.SetStatusAsync(Id, "approved")).Dispose();
        var issues = bold.Issues.Count;

        bold.Fail = false;
        using var edit = await api.ChangeAsync(HttpMethod.Put, $"/bookings/{Id}", EditJson(guests: 12), Id);

        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        Assert.HasCount(issues, bold.Issues);
        Assert.AreEqual(("failed", "pending"), await ShownAsync(api, Id));
    }

    [TestMethod]
    public async Task ARetryOfACompletionWhoseOrdinaryMailFailedAfterWebKeysWereSwitchedOffMailsItAgain()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Requested);
        (await api.SetStatusAsync(Id, "approved", notify: true)).Dispose();
        Assert.HasCount(1, bold.Issues);
        Assert.HasCount(1, api.Renter.Sent);
        Configure(api, "false");
        api.Renter.Accepted = false;

        using var first = await api.SetStatusAsync(Id, "completed", "Tot dan", notify: true);
        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
        Assert.HasCount(2, api.Renter.Sent, "The ordinary mail is tried, since there is no key mail.");

        api.Renter.Accepted = true;
        using var retry = await api.SetStatusAsync(Id, "completed", "Tot dan", notify: true);
        Assert.AreEqual(HttpStatusCode.OK, retry.StatusCode);
        Assert.HasCount(3, api.Renter.Sent);
        Assert.IsNull(api.Renter.Sent[2].WebKeyUrl);

        using var again = await api.SetStatusAsync(Id, "completed", "Tot dan", notify: true);
        Assert.AreEqual(HttpStatusCode.OK, again.StatusCode);
        Assert.HasCount(3, api.Renter.Sent, "An accepted mail is not sent again.");
    }

    [TestMethod]
    public async Task GroundsOnlyCompletesWithTheRegularOptionalEmail()
    {
        var bold = new BookingWebKeyProviderStub();
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved, building: "terrein");

        using var completed = await api.SetStatusAsync(Id, "completed", notify: true);
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        Assert.IsEmpty(bold.Issues);
        Assert.IsNull(api.Renter.Sent.Single().WebKeyUrl);
    }
}
