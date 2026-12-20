using System.Net;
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
        var budgets = new WebKeyBudgets(TimeSpan.FromSeconds(4), TimeSpan.FromMilliseconds(300), TimeSpan.Zero);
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
        var budgets = new WebKeyBudgets(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(3.5), TimeSpan.FromSeconds(3));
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

    private static readonly DateTimeOffset Past = DateTimeOffset.UtcNow.AddMinutes(-5);

    /// <summary>A stored key for a reservation on 2099-06-04 (morning of the large building).</summary>
    private static WebKeyRecord Key(string status, DateTimeOffset claimUntil) => new()
    {
        DesiredReference = "scpp-booking:test",
        ProviderReference = "scpp-booking:test",
        Status = status,
        ClaimUntil = claimUntil,
        Periods = [new(DateTimeOffset.Parse("2099-06-04T06:00:00Z"), DateTimeOffset.Parse("2099-06-04T10:00:00Z"))],
    };

    private static async Task<(string Status, string EmailStatus)> ShownAsync(ManagementApi api, string id)
    {
        using var detail = await api.SendAsync(HttpMethod.Get, $"/bookings/{id}", token: TestTokens.Karin());
        var key = (await ManagementApi.DataAsync(detail)).GetProperty("webKey");
        return (key.GetProperty("status").GetString()!, key.GetProperty("emailStatus").GetString()!);
    }

    private static string EditJson(int guests) => $$"""
        {"name":"Anne de Vries","email":"anne@example.org","building":"groot","groupType":"family","date":"2099-06-04","dayparts":["ochtend"],"guests":{{guests}}}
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
