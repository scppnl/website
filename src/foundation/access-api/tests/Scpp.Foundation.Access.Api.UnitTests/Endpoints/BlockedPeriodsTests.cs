using System.Net;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary><c>GET /access/blocked-periods</c>: when the clubhouse is rented, as start and end only, for every signed-in member.</summary>
[TestClass]
public sealed class BlockedPeriodsTests
{
    private static readonly DateOnly Saturday = new(2027, 3, 13);

    private static Task<HttpResponseMessage> GetAsync(AccessTestHost host, string query, string? token = null) =>
        host.SendWithTokenAsync(HttpMethod.Get, "/access/blocked-periods" + query, token ?? TestTokens.Valid());

    private static async Task<string[][]> PeriodsAsync(HttpResponseMessage response)
    {
        var data = await ApiBody.DataAsync(response);
        return [.. data.GetProperty("periods").EnumerateArray().Select(period => new[] { period.GetProperty("start").GetString()!, period.GetProperty("end").GetString()! })];
    }

    private static string Utc(int year, int month, int day, int hour) => AccessTestHost.Instant(FakeBookedSlots.At(year, month, day, hour));

    [TestMethod]
    public async Task AMemberWithoutAnyReservationSeesNoBlockedPeriods()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await GetAsync(host, "?from=2027-03-01&to=2027-03-31");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsEmpty(await PeriodsAsync(response));
    }

    [TestMethod]
    public async Task TheBlockedPeriodsAreMergedSortedAndInUtc()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Saturday.AddDays(7), 17, 22);
        host.Slots.Hold(Saturday, 12, 17);
        host.Slots.Hold(Saturday, 8, 12);
        host.Slots.Hold(Saturday.AddDays(7), 8, 12);

        using var response = await GetAsync(host, "?from=2027-03-01&to=2027-03-31");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        CollectionAssert.AreEqual(new[]
        {
            new[] { "2027-03-13T06:00:00Z", "2027-03-13T17:00:00Z" },
            new[] { "2027-03-20T06:00:00Z", "2027-03-20T12:00:00Z" },
            new[] { "2027-03-20T15:00:00Z", "2027-03-20T22:00:00Z" },
        }, await PeriodsAsync(response), new ArrayComparer());
    }

    [TestMethod]
    public async Task TheAnswerHoldsNothingButStartsAndEnds()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Saturday, 8, 12);

        using var response = await GetAsync(host, "?from=2027-03-13&to=2027-03-13");

        var data = await ApiBody.DataAsync(response);
        Assert.AreEqual(1, data.EnumerateObject().Count(), "only the periods");
        var period = data.GetProperty("periods").EnumerateArray().Single();
        CollectionAssert.AreEquivalent(new[] { "start", "end" }, period.EnumerateObject().Select(property => property.Name).ToArray());
    }

    [TestMethod]
    public async Task TheDaysAreDaysInAmsterdamAndBothIncluded()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await GetAsync(host, "?from=2027-03-13&to=2027-03-14");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        // Both days, from midnight on the 13th to midnight on the 15th in Amsterdam (UTC+1), with an hour of margin on each side.
        var read = host.Slots.Reads.Single();
        Assert.AreEqual(DateTimeOffset.Parse("2027-03-12T23:00:00Z").AddHours(-1), read.From);
        Assert.AreEqual(DateTimeOffset.Parse("2027-03-14T23:00:00Z").AddHours(1), read.To);
    }

    [TestMethod]
    public async Task ADayWhereSummerTimeStartsIsStillADayInAmsterdam()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(new DateOnly(2027, 3, 28), 8, 12);

        using var response = await GetAsync(host, "?from=2027-03-28&to=2027-03-28");

        CollectionAssert.AreEqual(new[] { new[] { Utc(2027, 3, 28, 7), Utc(2027, 3, 28, 13) } }, await PeriodsAsync(response), new ArrayComparer());
        var read = host.Slots.Reads.Single();
        Assert.AreEqual(DateTimeOffset.Parse("2027-03-27T23:00:00Z").AddHours(-1), read.From, "midnight is still UTC+1");
        Assert.AreEqual(DateTimeOffset.Parse("2027-03-28T22:00:00Z").AddHours(1), read.To, "the next midnight is UTC+2");
    }

    [TestMethod]
    public async Task APeriodThatReachesIntoTheRangeIsNotCut()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Saturday, 17, 22);

        using var response = await GetAsync(host, "?from=2027-03-14&to=2027-03-14");

        Assert.IsEmpty(await PeriodsAsync(response), "it ends at 23:00 the day before");
        using var evening = await GetAsync(host, "?from=2027-03-13&to=2027-03-13");
        CollectionAssert.AreEqual(new[] { new[] { Utc(2027, 3, 13, 16), Utc(2027, 3, 13, 23) } }, await PeriodsAsync(evening), new ArrayComparer());
    }

    [TestMethod]
    public async Task APeriodOfAnotherDayIsLeftOut()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Saturday.AddDays(3), 8, 12);

        using var response = await GetAsync(host, "?from=2027-03-13&to=2027-03-13");

        Assert.IsEmpty(await PeriodsAsync(response));
    }

    [TestMethod]
    public async Task ARangeOf731DaysIsAcceptedAndOneDayMoreIsNot()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await GetAsync(host, "?from=2027-01-01&to=2029-01-01");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, "731 days after the start, a day after what an access request can reach");
    }

    [TestMethod]
    [DataRow("?from=2000-01-01&to=2000-01-01", DisplayName = "the first supported day")]
    [DataRow("?from=2999-12-31&to=2999-12-31", DisplayName = "the last supported day")]
    public async Task TheFirstAndTheLastSupportedDayAreAccepted(string query)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await GetAsync(host, query);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.HasCount(1, host.Slots.Reads);
    }

    [TestMethod]
    [DataRow("", "from", "to", DisplayName = "no dates")]
    [DataRow("?to=2027-03-31", "from", null, DisplayName = "no from")]
    [DataRow("?from=2027-03-01", "to", null, DisplayName = "no to")]
    [DataRow("?from=1-3-2027&to=2027-03-31", "from", null, DisplayName = "from in another format")]
    [DataRow("?from=2027-03-01&to=2027-03-31T00:00:00Z", "to", null, DisplayName = "to with a time")]
    [DataRow("?from=2027-02-30&to=2027-03-31", "from", null, DisplayName = "a day that does not exist")]
    [DataRow("?from=2027-03-31&to=2027-03-01", "to", null, DisplayName = "to before from")]
    [DataRow("?from=2027-01-01&to=2029-01-02", "to", null, DisplayName = "732 days after the start")]
    [DataRow("?from=9999-12-31&to=9999-12-31", "from", "to", DisplayName = "the last day a date can hold, which has no day after it")]
    [DataRow("?from=2027-03-13&to=9999-12-30", "to", null, DisplayName = "a day whose widened query would overflow")]
    [DataRow("?from=0001-01-01&to=0001-01-01", "from", "to", DisplayName = "the first day a date can hold, which has no day before it")]
    [DataRow("?from=1999-12-31&to=2000-01-02", "from", null, DisplayName = "from before the first supported day")]
    [DataRow("?from=2999-12-31&to=3000-01-01", "to", null, DisplayName = "to after the last supported day")]
    public async Task InvalidDatesAreRefusedPerField(string query, string field, string? otherField)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await GetAsync(host, query);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        var fields = await ApiBody.FieldsAsync(response);
        Assert.IsTrue(fields.TryGetProperty(field, out _), field);
        Assert.AreEqual(otherField is null ? 1 : 2, fields.EnumerateObject().Count());
        Assert.IsEmpty(host.Slots.Reads, "nothing is read for a range that is not valid");
    }

    [TestMethod]
    public async Task WhenTheReservationsCannotBeReadTheAnswerIs503()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Down = true;

        using var response = await GetAsync(host, "?from=2027-03-01&to=2027-03-31");

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual("unavailable", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.Contains("FailureCategory=\"network\"", host.LogText());
    }

    [TestMethod]
    public async Task AMemberWithoutPermissionsMayReadThemAndOnlyReadsTheSlots()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Saturday, 8, 12);

        using var response = await GetAsync(host, "?from=2027-03-13&to=2027-03-13", TestTokens.WithPermissions());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.FirestoreCalls.Count, "the requests are not read, and nothing is written");
        Assert.IsEmpty(host.Bold.Calls);
    }

    [TestMethod]
    public async Task OnlyTheMethodGetExists()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, "/access/blocked-periods?from=2027-03-01&to=2027-03-31", TestTokens.Manager());

        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    private sealed class ArrayComparer : System.Collections.IComparer
    {
        public int Compare(object? x, object? y) => x is string[] left && y is string[] right && left.SequenceEqual(right) ? 0 : 1;
    }
}
