using System.Net;
using System.Text.Json;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>
/// A pending or approved request for a time in which the clubhouse is rented carries the blocked periods that overlap it, so the
/// managers see a warning. Nothing is changed by it, and a check that cannot be done is never shown as "no conflicts".
/// </summary>
[TestClass]
public sealed class ReservedPeriodsTests
{
    private const string Id = AccessRequests.Id;
    private const string Other = "cccccccccccccccccccc";

    private static readonly DateTimeOffset Soon = AccessRequests.Seconds(DateTimeOffset.UtcNow.AddDays(3));

    /// <summary>The request of <see cref="AccessRequests.Pending"/> that starts <see cref="Soon"/> lasts six hours.</summary>
    private static void HoldInsideTheRequest(AccessTestHost host) => host.Slots.Hold(Soon.AddHours(2), Soon.AddHours(4));

    private static async Task<JsonElement> GetAsync(AccessTestHost host, string id = Id)
    {
        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests/" + id, TestTokens.Karin());
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return await ApiBody.DataAsync(response);
    }

    private static async Task<Dictionary<string, JsonElement>> ListAsync(AccessTestHost host)
    {
        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests", TestTokens.Karin());
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return (await ApiBody.DataAsync(response)).EnumerateArray().ToDictionary(item => item.GetProperty("id").GetString()!);
    }

    [TestMethod]
    public async Task APendingRequestCarriesTheBlockedPeriodsThatOverlapIt()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(start: Soon));
        HoldInsideTheRequest(host);

        var data = await GetAsync(host);

        var periods = data.GetProperty("reservedPeriods").EnumerateArray().ToArray();
        Assert.HasCount(1, periods);
        Assert.AreEqual(AccessTestHost.Instant(Soon.AddHours(1)), periods[0].GetProperty("start").GetString(), "an hour before the rented hours");
        Assert.AreEqual(AccessTestHost.Instant(Soon.AddHours(5)), periods[0].GetProperty("end").GetString(), "an hour after them");
        CollectionAssert.AreEquivalent(new[] { "start", "end", "bookingIds" }, periods[0].EnumerateObject().Select(property => property.Name).ToArray(), "times and the reservation ids, nothing about who rents");
        CollectionAssert.AreEqual(new[] { "booking-1" }, periods[0].GetProperty("bookingIds").EnumerateArray().Select(id => id.GetString()).ToArray());
        Assert.IsFalse(data.TryGetProperty("reservedPeriodsUnavailable", out _));
    }

    [TestMethod]
    public async Task APeriodNamesEveryReservationThatMakesItUpOnce()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(start: Soon));
        // Two dayparts of one reservation and, back to back, one of another: one blocked period, two reservations.
        host.Slots.Hold(Soon.AddHours(1), Soon.AddHours(2), "booking-a");
        host.Slots.Hold(Soon.AddHours(2), Soon.AddHours(3), "booking-a");
        host.Slots.Hold(Soon.AddHours(3), Soon.AddHours(4), "booking-b");

        var periods = (await GetAsync(host)).GetProperty("reservedPeriods").EnumerateArray().ToArray();

        Assert.HasCount(1, periods);
        CollectionAssert.AreEqual(new[] { "booking-a", "booking-b" }, periods[0].GetProperty("bookingIds").EnumerateArray().Select(id => id.GetString()).ToArray());
    }

    [TestMethod]
    public async Task AnApprovedRequestCarriesThemToo()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved, start: Soon));
        HoldInsideTheRequest(host);

        Assert.AreEqual(1, (await GetAsync(host)).GetProperty("reservedPeriods").GetArrayLength());
    }

    [TestMethod]
    public async Task ARequestThatTheBlockedPeriodOnlyTouchesHasNoWarning()
    {
        await using var host = await AccessTestHost.StartAsync();
        // The request runs from Soon to Soon+6h. This blocked period ends exactly where the request starts.
        host.Cloud.Seed(AccessRequests.Pending(start: Soon));
        host.Slots.Hold(Soon.AddHours(-5), Soon.AddHours(-1));

        var data = await GetAsync(host);

        Assert.IsFalse(data.TryGetProperty("reservedPeriods", out _));
        Assert.IsFalse(data.TryGetProperty("reservedPeriodsUnavailable", out _), "Having looked and found nothing is not the same as not having been able to look.");
    }

    [TestMethod]
    public async Task ARejectedRequestHasNoWarningAndNothingIsRead()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Rejected, start: Soon));
        HoldInsideTheRequest(host);

        var data = await GetAsync(host);

        Assert.IsFalse(data.TryGetProperty("reservedPeriods", out _));
        Assert.IsEmpty(host.Slots.Reads);
    }

    [TestMethod]
    public async Task ARequestThatHasEndedHasNoWarningAndNothingIsRead()
    {
        await using var host = await AccessTestHost.StartAsync();
        var past = AccessRequests.Seconds(DateTimeOffset.UtcNow.AddDays(-2));
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved, start: past));
        host.Slots.Hold(past.AddHours(2), past.AddHours(4));

        var data = await GetAsync(host);

        Assert.IsFalse(data.TryGetProperty("reservedPeriods", out _));
        Assert.IsEmpty(host.Slots.Reads, "Nothing can conflict with a time that has passed.");
    }

    [TestMethod]
    public async Task ARequestHasTheSameWarningInTheListAsOnItsOwn()
    {
        await using var host = await AccessTestHost.StartAsync();
        // Two rentals by different renters that join up into one blocked period (their margins touch), each next to a different request.
        host.Cloud.Seed(AccessRequests.Pending(Id, start: Soon));
        host.Cloud.Seed(AccessRequests.Pending(Other, start: Soon.AddHours(8)));
        host.Slots.Hold(Soon.AddHours(4), Soon.AddHours(5), "booking-a");
        host.Slots.Hold(Soon.AddHours(7), Soon.AddHours(8), "booking-b");

        var list = await ListAsync(host);
        var first = await GetAsync(host, Id);
        var second = await GetAsync(host, Other);

        Assert.AreEqual(first.GetProperty("reservedPeriods").GetRawText(), list[Id].GetProperty("reservedPeriods").GetRawText());
        Assert.AreEqual(second.GetProperty("reservedPeriods").GetRawText(), list[Other].GetProperty("reservedPeriods").GetRawText());
        Assert.AreEqual("booking-a", Single(list[Id]), "The rental next to the other request does not join in.");
        Assert.AreEqual("booking-b", Single(list[Other]));
    }

    private static string Single(JsonElement request) =>
        request.GetProperty("reservedPeriods").EnumerateArray().Single().GetProperty("bookingIds").EnumerateArray().Single().GetString()!;

    [TestMethod]
    public async Task ARentalThatIsOverIsNoWarningOnARequestThatIsStillRunning()
    {
        await using var host = await AccessTestHost.StartAsync();
        var now = AccessRequests.Seconds(DateTimeOffset.UtcNow);
        // The request runs from three hours ago to three hours from now. The morning rental, margin included, ended an hour ago.
        host.Cloud.Seed(AccessRequests.Pending(start: now.AddHours(-3)));
        host.Slots.Hold(now.AddHours(-6), now.AddHours(-2), "over");

        var data = await GetAsync(host);

        Assert.IsFalse(data.TryGetProperty("reservedPeriods", out _));
        Assert.IsFalse(data.TryGetProperty("reservedPeriodsUnavailable", out _));
    }

    [TestMethod]
    public async Task ARentalThatIsOverButStillInItsLastHourOfMarginIsStillAWarning()
    {
        await using var host = await AccessTestHost.StartAsync();
        var now = AccessRequests.Seconds(DateTimeOffset.UtcNow);
        host.Cloud.Seed(AccessRequests.Pending(start: now.AddHours(-3)));
        host.Slots.Hold(now.AddHours(-4), now.AddMinutes(-30), "just-over");

        var data = await GetAsync(host);

        Assert.AreEqual(1, data.GetProperty("reservedPeriods").GetArrayLength(), "The renter may still be leaving.");
    }

    [TestMethod]
    public async Task TheListReadsTheReservationsOnceForAllTheRequests()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(Id, start: Soon));
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved, id: Other, start: Soon.AddDays(10)));
        host.Cloud.Seed(AccessRequests.Pending("dddddddddddddddddddd", start: Soon.AddDays(20)));
        HoldInsideTheRequest(host);
        host.Slots.Hold(Soon.AddDays(10).AddHours(1), Soon.AddDays(10).AddHours(3));

        var list = await ListAsync(host);

        Assert.AreEqual(1, list[Id].GetProperty("reservedPeriods").GetArrayLength());
        Assert.AreEqual(1, list[Other].GetProperty("reservedPeriods").GetArrayLength());
        Assert.IsFalse(list["dddddddddddddddddddd"].TryGetProperty("reservedPeriods", out _), "Each request gets only the periods that overlap it.");
        Assert.HasCount(1, host.Slots.Reads, "One read, over the days of all the requests.");
    }

    [TestMethod]
    public async Task ApprovingAConflictingRequestIsNotRefusedAndTheAnswerCarriesTheWarning()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(start: Soon));
        HoldInsideTheRequest(host);

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, $"/access/requests/{Id}/decision", TestTokens.Karin(), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, "A warning never stops a decision.");
        var data = await ApiBody.DataAsync(response);
        Assert.AreEqual("approved", data.GetProperty("status").GetString());
        Assert.AreEqual(1, data.GetProperty("reservedPeriods").GetArrayLength());
        Assert.AreEqual(AccessRequestStatus.Approved, host.Cloud.Stored(Id)!.Status);
    }

    [TestMethod]
    public async Task WithdrawingTheDecisionKeepsTheWarningOnThePendingRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved, start: Soon));
        HoldInsideTheRequest(host);

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, $"/access/requests/{Id}/decision", TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = await ApiBody.DataAsync(response);
        Assert.AreEqual("pending", data.GetProperty("status").GetString());
        Assert.AreEqual(1, data.GetProperty("reservedPeriods").GetArrayLength());
    }

    [TestMethod]
    public async Task ASubmissionIsAnsweredWithoutAWarningBecauseItIsRefusedWhenItConflicts()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid(), AccessTestHost.SubmitBody);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.IsFalse((await ApiBody.DataAsync(response)).TryGetProperty("reservedPeriods", out _));
    }

    [TestMethod]
    public async Task AFailedCheckIsReportedAsUnavailableAndNeverAsNoConflicts()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(Id, start: Soon));
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Rejected, id: Other, start: Soon));
        host.Slots.Down = true;

        var list = await ListAsync(host);

        Assert.IsTrue(list[Id].GetProperty("reservedPeriodsUnavailable").GetBoolean(), "The requests are answered all the same, marked as unchecked.");
        Assert.IsFalse(list[Id].TryGetProperty("reservedPeriods", out _));
        Assert.IsFalse(list[Other].TryGetProperty("reservedPeriodsUnavailable", out _), "A rejected request has nothing to check.");
    }

    [TestMethod]
    public async Task AFailedCheckDoesNotStopADecision()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(start: Soon));
        host.Slots.Down = true;

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, $"/access/requests/{Id}/decision", TestTokens.Karin(), """{"outcome":"approved"}""");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsTrue((await ApiBody.DataAsync(response)).GetProperty("reservedPeriodsUnavailable").GetBoolean());
        Assert.AreEqual(AccessRequestStatus.Approved, host.Cloud.Stored(Id)!.Status);
    }

    [TestMethod]
    public async Task OnlyTheStartAndTheEndOfARentedPeriodLeaveTheApiAndNothingIsLogged()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(start: Soon));
        HoldInsideTheRequest(host);
        host.Slots.Down = true;

        Assert.IsTrue((await GetAsync(host)).GetProperty("reservedPeriodsUnavailable").GetBoolean());

        Assert.DoesNotContain("mila@scpp.nl", host.LogText(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The booking API reads three fields of an access request, with a field mask: <c>status</c>, <c>start</c> and <c>end</c>. They are
    /// a contract, documented in this API's README and pinned from the other side by the booking API's tests. This test fails when this
    /// API stops writing them as the booking API reads them, so a change has to be made on purpose.
    /// </summary>
    [TestMethod]
    [DataRow(AccessRequestStatus.Pending, "pending")]
    [DataRow(AccessRequestStatus.Approved, "approved")]
    [DataRow(AccessRequestStatus.Rejected, "rejected")]
    public async Task TheFieldsTheBookingApiReadsAreStoredAsItExpects(AccessRequestStatus status, string wire)
    {
        var request = AccessRequests.Pending(start: DateTimeOffset.Parse("2099-06-04T07:00:00Z")) with { Status = status };

        var document = JsonDocument.Parse(await FirestoreAccessRequestDocument.ToContent(request).ReadAsStringAsync());

        var fields = document.RootElement.GetProperty("fields");
        Assert.AreEqual(wire, FirestoreFieldReader.Text(fields, "status"));
        Assert.AreEqual(DateTimeOffset.Parse("2099-06-04T07:00:00Z"), FirestoreFieldReader.Instant(fields, "start"));
        Assert.AreEqual(DateTimeOffset.Parse("2099-06-04T13:00:00Z"), FirestoreFieldReader.Instant(fields, "end"));
    }

    [TestMethod]
    public void TheCollectionIsTheOneTheBookingApiReads()
    {
        Assert.AreEqual("access-requests", FirestoreAccessRequestStore.Collection);
    }
}
