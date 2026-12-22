using System.Net;
using Scpp.Foundation.Booking.Api.WebKeys;
using System.Text.Json.Nodes;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;
[TestClass]
public sealed class BoldWebKeyHostTests
{
    private const string Id = ManagementApi.FirstId;

    [TestMethod]
    [DataRow("groot", BoldWebKeyStub.LargeFrontDoor, false)]
    [DataRow("klein", BoldWebKeyStub.SmallFrontDoor, false)]
    [DataRow("beide", BoldWebKeyStub.BothFrontDoors, true)]
    public async Task CompletingMakesOneShareAndMailsItsLinkAndCancellingDeletesIt(string building, long source, bool group)
    {
        var bold = new BoldWebKeyStub();
        await using var api = await ManagementApi.StartAsync(bold: bold);
        await api.SeedAsync(Id, BookingStatus.Approved, dayparts: ["middag", "avond"], building: building);

        using var completed = await api.SetStatusAsync(Id, "completed");

        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        var share = bold.Shares.Single();
        Assert.AreEqual(source, group ? share.DeviceGroupId : share.DeviceId);
        Assert.AreEqual("12:00:00", share.Body["startTime"]!.GetValue<string>());
        Assert.AreEqual("22:00:00", share.Body["endTime"]!.GetValue<string>());
        Assert.AreEqual(share.WebKey, api.Renter.Sent.Single().WebKeyUrl);
        var key = (await ManagementApi.DataAsync(completed)).GetProperty("webKey");
        Assert.AreEqual("ready", key.GetProperty("status").GetString());
        Assert.AreEqual("sent", key.GetProperty("emailStatus").GetString());
        Assert.DoesNotContain(share.WebKey!, api.Log.Text());

        using var cancelled = await api.SetStatusAsync(Id, "cancelled");
        Assert.AreEqual(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.IsEmpty(bold.Shares);
        Assert.AreEqual("revoked", (await ManagementApi.DataAsync(cancelled)).GetProperty("webKey").GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task CancellingDeletesTheShareByItsStoredIdAndThenTheUser()
    {
        var bold = new BoldWebKeyStub();
        await using var api = await ManagementApi.StartAsync(bold: bold);
        await api.SeedAsync(Id, BookingStatus.Approved);
        using var completed = await api.SetStatusAsync(Id, "completed");
        var share = bold.Shares.Single();
        Assert.AreEqual("Anne", bold.Users.Single().Body["firstName"]!.GetValue<string>());
        var before = bold.Calls.Count;

        using var cancelled = await api.SetStatusAsync(Id, "cancelled");

        Assert.AreEqual("revoked", (await ManagementApi.DataAsync(cancelled)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsEmpty(bold.Shares);
        Assert.IsEmpty(bold.Users);
        var calls = bold.Calls.Skip(before).ToArray();
        Assert.AreEqual($"/v2/shares/{share.Id}", calls[0].Path);
        Assert.IsFalse(calls.Any(call => call is { Method: "GET", Path: "/v2/shares" }), "A known share id needs no lookup.");
    }

    [TestMethod]
    public async Task WithoutAStoredShareIdAndNothingUnderTheReferenceTheKeyCountsAsRevoked()
    {
        var bold = new BoldWebKeyStub();
        await using var api = await ManagementApi.StartAsync(bold: bold);
        var key = new Scpp.Foundation.Booking.Api.WebKeys.WebKeyRecord
        {
            DesiredReference = "scpp-booking:test", ProviderReference = "scpp-booking:test", Status = "ready",
            Periods = [new(DateTimeOffset.Parse("2099-06-04T06:00:00Z"), DateTimeOffset.Parse("2099-06-04T10:00:00Z"))],
        };
        await api.SeedAsync(Id, BookingStatus.Completed, webKey: key);

        using var cancelled = await api.SetStatusAsync(Id, "cancelled");

        Assert.AreEqual(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.AreEqual("revoked", (await ManagementApi.DataAsync(cancelled)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsFalse(bold.Calls.Any(call => call.Method == "DELETE"));
    }

    [TestMethod]
    public async Task WithoutAStoredShareIdAndAnInconclusiveLookupTheRevocationIsLeftToAManager()
    {
        var bold = new BoldWebKeyStub { Refuse = call => call is { Method: "GET", Path: "/v2/shares" } ? HttpStatusCode.ServiceUnavailable : null };
        await using var api = await ManagementApi.StartAsync(bold: bold);
        var key = new Scpp.Foundation.Booking.Api.WebKeys.WebKeyRecord
        {
            DesiredReference = "scpp-booking:test", ProviderReference = "scpp-booking:test", Status = "ready",
            Periods = [new(DateTimeOffset.Parse("2099-06-04T06:00:00Z"), DateTimeOffset.Parse("2099-06-04T10:00:00Z"))],
        };
        await api.SeedAsync(Id, BookingStatus.Completed, webKey: key);

        using var cancelled = await api.SetStatusAsync(Id, "cancelled");

        Assert.AreEqual("revocation-failed", (await ManagementApi.DataAsync(cancelled)).GetProperty("webKey").GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task TheRenterNameAndTheBookingGoToBoldAndNothingElseAboutTheRenter()
    {
        var bold = new BoldWebKeyStub();
        await using var api = await ManagementApi.StartAsync(bold: bold);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var completed = await api.SetStatusAsync(Id, "completed");

        var user = bold.Users.Single();
        Assert.AreEqual($"Reservering {Id}", user.Body["remarks"]!.GetValue<string>());
        Assert.AreEqual("de Vries", user.Body["lastName"]!.GetValue<string>());
        Assert.DoesNotContain("anne@example.org", string.Join(' ', bold.Calls.Select(call => call.Body)));
        Assert.DoesNotContain("Anne", api.Log.Text());
    }

    [TestMethod]
    public async Task AShareWhoseAnswerWasLostIsFoundThroughTheSavedUserEvenWhenTheUserWasRenamed()
    {
        var bold = new BoldWebKeyStub();
        bold.LoseCreateAnswers(1);
        await using var api = await ManagementApi.StartAsync(bold: bold);
        await api.SeedAsync(Id, BookingStatus.Approved);
        using var completed = await api.SetStatusAsync(Id, "completed");
        Assert.AreEqual("failed", (await ManagementApi.DataAsync(completed)).GetProperty("webKey").GetProperty("status").GetString());
        var stored = JsonNode.Parse(api.Stored(Id)["webKey"]!["stringValue"]!.GetValue<string>())!;
        Assert.AreEqual(bold.Users.Single().Id, stored["providerUserId"]!.GetValue<long>());
        Assert.IsNull(stored["providerShareId"]);
        bold.RenameUser(bold.Users.Single().Id, "changed-in-the-portal");

        using var cancelled = await api.SetStatusAsync(Id, "cancelled");

        Assert.AreEqual("revoked", (await ManagementApi.DataAsync(cancelled)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsEmpty(bold.Shares);
        Assert.HasCount(1, bold.Users);
    }

    [TestMethod]
    public async Task CancellingKeepsAUserThatSomeoneLinkedToAnAccountButDeletesTheShare()
    {
        var bold = new BoldWebKeyStub();
        await using var api = await ManagementApi.StartAsync(bold: bold);
        await api.SeedAsync(Id, BookingStatus.Approved);
        using var completed = await api.SetStatusAsync(Id, "completed");
        bold.Users.Single().Body["account"] = JsonNode.Parse("""{"id":5,"firstName":"Hidden","lastName":"Person"}""");

        using var cancelled = await api.SetStatusAsync(Id, "cancelled");

        Assert.AreEqual("revoked", (await ManagementApi.DataAsync(cancelled)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsEmpty(bold.Shares);
        Assert.HasCount(1, bold.Users);
    }

    [TestMethod]
    public async Task TheUserIsSavedBeforeTheShareIsMadeSoATimeoutDuringTheShareLeavesIt()
    {
        var bold = new BoldWebKeyStub { DelayFor = call => call is { Method: "POST", Path: "/v2/shares" } ? TimeSpan.FromSeconds(30) : TimeSpan.Zero };
        var budgets = new WebKeyBudgets(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(1.2), TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(0.5));
        await using var api = await ManagementApi.StartAsync(bold: bold, budgets: budgets);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var completed = await api.SetStatusAsync(Id, "completed");

        Assert.AreEqual("failed", (await ManagementApi.DataAsync(completed)).GetProperty("webKey").GetProperty("status").GetString());
        var stored = JsonNode.Parse(api.Stored(Id)["webKey"]!["stringValue"]!.GetValue<string>())!;
        Assert.AreEqual(bold.Users.Single().Id, stored["providerUserId"]!.GetValue<long>());

        bold.DelayFor = null;
        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual("ready", (await ManagementApi.DataAsync(retry)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.HasCount(1, bold.Users);
        Assert.HasCount(1, bold.Shares);
    }

    [TestMethod]
    public async Task AStoredReservationWithAGapFailsItsKeyAndNothingIsSentToBold()
    {
        var bold = new BoldWebKeyStub();
        await using var api = await ManagementApi.StartAsync(bold: bold);
        await api.SeedAsync(Id, BookingStatus.Approved, dayparts: ["ochtend", "avond"], building: "beide");

        using var completed = await api.SetStatusAsync(Id, "completed", notify: true);

        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
        Assert.AreEqual("completed", api.StoredStatus(Id));
        Assert.AreEqual("failed", (await ManagementApi.DataAsync(completed)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsEmpty(bold.Shares);
        Assert.IsEmpty(api.Renter.Sent);
    }

    [TestMethod]
    public async Task ALinkOnAnotherHostIsNotMailed()
    {
        var bold = new BoldWebKeyStub { LinkHost = "keys.example.org" };
        await using var api = await ManagementApi.StartAsync(bold: bold);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var completed = await api.SetStatusAsync(Id, "completed");

        Assert.AreEqual("failed", (await ManagementApi.DataAsync(completed)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.IsEmpty(api.Renter.Sent);
    }

    [TestMethod]
    public async Task BoldBeingDownFailsTheKeyAndAManagerRetryTakesOverTheShareThatWasMade()
    {
        var bold = new BoldWebKeyStub();
        bold.LoseCreateAnswers(1);
        await using var api = await ManagementApi.StartAsync(bold: bold);
        await api.SeedAsync(Id, BookingStatus.Approved);

        using var completed = await api.SetStatusAsync(Id, "completed");
        Assert.AreEqual("failed", (await ManagementApi.DataAsync(completed)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.HasCount(1, bold.Shares);

        using var retry = await api.SendAsync(HttpMethod.Put, $"/bookings/{Id}/web-key", token: TestTokens.Karin(), ifMatch: api.Etag(Id));
        Assert.AreEqual("ready", (await ManagementApi.DataAsync(retry)).GetProperty("webKey").GetProperty("status").GetString());
        Assert.HasCount(1, bold.Shares);
        Assert.AreEqual(bold.Shares[0].WebKey, api.Renter.Sent.Single().WebKeyUrl);
    }
}
