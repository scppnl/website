using System.Net;
using Scpp.Foundation.Booking.Api.Email;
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
    public async Task SplitDaypartsKeepTheirGapAndReviewWithholdsMail()
    {
        var bold = new BookingWebKeyProviderStub { Review = true };
        await using var api = await ManagementApi.StartAsync(bold);
        await api.SeedAsync(Id, BookingStatus.Approved, dayparts: ["ochtend", "avond"], building: "beide");

        using var completed = await api.SetStatusAsync(Id, "completed", notify: true);
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        var periods = bold.Issues.Single().Periods;
        Assert.HasCount(2, periods);
        Assert.AreEqual(TimeSpan.FromHours(5), periods[1].Start - periods[0].End);
        Assert.IsEmpty(api.Renter.Sent);
        Assert.AreEqual("review", (await ManagementApi.DataAsync(completed)).GetProperty("webKey").GetProperty("status").GetString());
    }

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
