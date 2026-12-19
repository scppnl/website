using System.Net;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>
/// <c>POST /access/requests</c> while the clubhouse is rented: a period that overlaps a held daypart, with an hour on each side, is
/// refused before anything else happens, and a check that cannot be done refuses too.
/// </summary>
[TestClass]
public sealed class SubmitAccessRequestReservedTests
{
    // Whole seconds, as the API reads them.
    private static readonly DateTimeOffset Start = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddDays(10).ToUnixTimeSeconds());
    private static readonly TimeSpan Duration = TimeSpan.FromHours(2);

    private static Task<HttpResponseMessage> SubmitAsync(AccessTestHost host, DateTimeOffset? start = null, string? email = null) =>
        host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid(new TokenSpec { Email = email ?? "mila@scpp.nl" }),
            AccessTestHost.SubmitJson(start ?? Start, Duration));

    private static async Task AssertRefusedWithNothingDoneAsync(AccessTestHost host, HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.AreEqual(status, response.StatusCode);
        Assert.AreEqual(code, (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.AreEqual(0, host.Cloud.Writes, "nothing is stored");
        Assert.IsEmpty(host.Gmail.Mail, "the board is not mailed");
        Assert.IsEmpty(host.Bold.Calls, "Bold is not asked");
    }

    [TestMethod]
    public async Task AnAccessPeriodInsideARentedDaypartIsRefusedWithNothingStoredMailedOrSentToBold()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddHours(-1), Start.AddHours(4));

        using var response = await SubmitAsync(host);

        await AssertRefusedWithNothingDoneAsync(host, response, HttpStatusCode.Conflict, "period-reserved");
    }

    [TestMethod]
    public async Task TheAnswerNamesNoPeriodsAndNoRenter()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddHours(-1), Start.AddHours(4));

        using var response = await SubmitAsync(host);

        var error = await ApiBody.ErrorAsync(response);
        Assert.AreEqual(409, error.GetProperty("status").GetInt32());
        Assert.IsFalse(error.TryGetProperty("fields", out _));
        Assert.DoesNotContain(AccessTestHost.Instant(Start), error.GetRawText());
    }

    [TestMethod]
    public async Task AccessThatEndsAnHourBeforeTheDaypartStartsReachesIntoTheHourOfMargin()
    {
        await using var host = await AccessTestHost.StartAsync();
        // The request ends at Start + 2h; the daypart starts at Start + 2h30, so its margin begins at Start + 1h30.
        host.Slots.Hold(Start.AddHours(2.5), Start.AddHours(8));

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
    }

    [TestMethod]
    public async Task AccessThatEndsWhereTheMarginStartsIsAllowed()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddHours(3), Start.AddHours(8));

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual(1, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task AccessThatStartsWhereTheMarginEndsIsAllowed()
    {
        await using var host = await AccessTestHost.StartAsync();
        // The daypart ends at Start - 1h, and its margin an hour later, at Start.
        host.Slots.Hold(Start.AddHours(-6), Start.AddHours(-1));

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
    }

    [TestMethod]
    public async Task AccessThatStartsInTheHourAfterTheDaypartIsRefused()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddHours(-6), Start.AddMinutes(-30));

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
    }

    [TestMethod]
    public async Task AccessThatSpansAWholeRentedDaypartIsRefused()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddMinutes(30), Start.AddMinutes(90));

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
    }

    [TestMethod]
    public async Task ADaypartAnotherDayDoesNotMatter()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddDays(1), Start.AddDays(1).AddHours(5));
        host.Slots.Hold(Start.AddDays(-1), Start.AddDays(-1).AddHours(5));

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
    }

    [TestMethod]
    public async Task EveryLockIsBlockedWhateverTheReservationRents()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddHours(-1), Start.AddHours(4));
        var oneLock = $$"""{"category":"kamp","locks":["magazijn-buitendeur"],"start":"{{AccessTestHost.Instant(Start)}}","end":"{{AccessTestHost.Instant(Start + Duration)}}","reason":"{{AccessTestHost.Reason}}"}""";

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid(), oneLock);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
    }

    [TestMethod]
    public async Task ARequestThatIsNotValidIsAnsweredWithItsErrorsBeforeTheReservationsAreRead()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddHours(-1), Start.AddHours(4));
        var past = $$"""{"category":"kamp","locks":[],"start":"{{AccessTestHost.Instant(Start)}}","end":"{{AccessTestHost.Instant(Start + Duration)}}","reason":"{{AccessTestHost.Reason}}"}""";

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid(), past);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.IsEmpty(host.Slots.Reads);
    }

    [TestMethod]
    public async Task TheReservationsAreCheckedBeforeBoldIsAsked()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddHours(-1), Start.AddHours(4));

        using var response = await SubmitAsync(host, email: "nieuw.lid@scpp.nl");

        Assert.AreEqual("period-reserved", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString(), "not bold-user-not-found");
        Assert.IsEmpty(host.Bold.Calls);
    }

    [TestMethod]
    public async Task OnlyTheDaypartsAroundTheRequestedPeriodAreRead()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        // Once before Bold is asked, and once in the transaction that stores the request.
        Assert.HasCount(2, host.Slots.Reads);
        foreach (var read in host.Slots.Reads) {
            Assert.AreEqual(Start.AddHours(-1), read.From);
            Assert.AreEqual(Start.AddHours(3), read.To);
        }
    }

    [TestMethod]
    public async Task WhenTheReservationsCannotBeReadNothingIsStoredAndTheAnswerIs503()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Down = true;

        using var response = await SubmitAsync(host);

        await AssertRefusedWithNothingDoneAsync(host, response, HttpStatusCode.ServiceUnavailable, "unavailable");
    }

    [TestMethod]
    public async Task ARefusalIsLoggedWithoutTheRequesterOrThePeriod()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddHours(-1), Start.AddHours(4));
        using var refused = await SubmitAsync(host, email: "mila@scpp.nl");
        host.Slots.Down = true;
        using var unavailable = await SubmitAsync(host, email: "mila@scpp.nl");

        var log = host.LogText();

        Assert.Contains("the period is reserved", log);
        Assert.Contains("FailureCategory=\"network\"", log);
        Assert.DoesNotContain("mila", log);
        Assert.DoesNotContain(AccessTestHost.Instant(Start)[..13], log);
    }
}
