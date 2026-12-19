using System.Net;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

[TestClass]
public sealed class AccessRequestCategoryTests
{
    private const string Requests = "/access/requests";

    [TestMethod]
    [DataRow("draaidag", "start", DayOfWeek.Tuesday, 3)]
    [DataRow("draaidag", "end", DayOfWeek.Saturday, 24)]
    [DataRow("afwijkende-draaidag", "end", DayOfWeek.Tuesday, 24)]
    [DataRow("ophalen-uitleen-materiaal", "end", DayOfWeek.Tuesday, 24)]
    [DataRow("voorbereiden-opruimen-programma", "end", DayOfWeek.Tuesday, 24)]
    [DataRow("overig", "end", DayOfWeek.Tuesday, 24)]
    public async Task ThePostEndpointEnforcesTheVenueDateRules(string category, string field, DayOfWeek weekday, int hours)
    {
        await using var host = await AccessTestHost.StartAsync();
        var body = Submission(Upcoming(weekday), TimeSpan.FromHours(hours), $"\"{category}\"");

        using var rejected = await host.SendWithTokenAsync(HttpMethod.Post, Requests, TestTokens.Valid(), body);

        Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.IsTrue((await ApiBody.FieldsAsync(rejected)).TryGetProperty(field, out _));
        AssertNoSideEffects(host);
    }

    [TestMethod]
    public async Task DraaidagCanEndAtTheMidnightBoundary()
    {
        await using var host = await AccessTestHost.StartAsync();
        var start = Upcoming(DayOfWeek.Saturday);
        var nextDay = TimeZoneInfo.ConvertTime(start, VenueTime.Zone).Date.AddDays(1);
        var midnight = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(nextDay, VenueTime.Zone));

        using var created = await host.SendWithTokenAsync(HttpMethod.Post, Requests, TestTokens.Valid(),
            Submission(start, midnight - start, "\"draaidag\""));
        using var rejected = await host.SendWithTokenAsync(HttpMethod.Post, Requests, TestTokens.Valid(),
            Submission(start, midnight - start + TimeSpan.FromSeconds(1), "\"draaidag\""));

        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        Assert.AreEqual(AccessTestHost.Instant(midnight), (await ApiBody.DataAsync(created)).GetProperty("end").GetString());
        Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.IsTrue((await ApiBody.FieldsAsync(rejected)).TryGetProperty("end", out _));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("null")]
    [DataRow("\"unknown\"")]
    [DataRow("1")]
    [DataRow("\"1\"")]
    [DataRow("{}")]
    [DataRow("\"draaidag, kamp\"")]
    public async Task AnAbsentOrInvalidCategoryIsRejected(string category)
    {
        await using var host = await AccessTestHost.StartAsync();
        var body = Submission(Upcoming(DayOfWeek.Saturday), TimeSpan.FromHours(2), category);

        using var rejected = await host.SendWithTokenAsync(HttpMethod.Post, Requests, TestTokens.Valid(), body);

        Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
        AssertNoSideEffects(host);
    }

    [TestMethod]
    public async Task CategoriesAreStoredAndReturnedThroughManagementUpdates()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        var member = TestTokens.Create(new TokenSpec { Email = "mila@scpp.nl", Name = "Mila Koster" });
        var manager = TestTokens.Karin();
        using var created = await host.SendWithTokenAsync(HttpMethod.Post, Requests, member,
            Submission(Upcoming(DayOfWeek.Saturday), TimeSpan.FromHours(2), "\"draaidag\""));
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        var path = created.Headers.Location!.OriginalString;

        await AssertCategoryAsync(created);
        using var list = await host.SendWithTokenAsync(HttpMethod.Get, Requests, manager);
        var requests = (await ApiBody.DataAsync(list)).EnumerateArray().ToArray();
        Assert.AreEqual("draaidag", requests.Single(r => path.EndsWith(r.GetProperty("id").GetString()!, StringComparison.Ordinal))
            .GetProperty("category").GetString());
        Assert.IsFalse(requests.Single(r => r.GetProperty("id").GetString() == AccessRequests.Id).TryGetProperty("category", out _));

        using var detail = await host.SendWithTokenAsync(HttpMethod.Get, path, manager);
        await AssertCategoryAsync(detail);
        using var approved = await host.SendWithTokenAsync(HttpMethod.Put, path + "/decision", manager,
            """{"outcome":"approved","notify":false,"category":"overig"}""");
        await AssertCategoryAsync(approved);
        using var synced = await host.SendWithTokenAsync(HttpMethod.Put, path + "/lock-access", manager);
        await AssertCategoryAsync(synced);
        using var rejected = await host.SendWithTokenAsync(HttpMethod.Put, path + "/decision", manager,
            """{"outcome":"rejected","comment":"Graag een andere week.","notify":false}""");
        await AssertCategoryAsync(rejected);
        using var withdrawn = await host.SendWithTokenAsync(HttpMethod.Delete, path + "/decision", manager);
        await AssertCategoryAsync(withdrawn);
        using var saved = await host.SendWithTokenAsync(HttpMethod.Get, path, manager);
        await AssertCategoryAsync(saved);
    }

    [TestMethod]
    public async Task ACategoryFromANewerApiSurvivesListingAndDecisionUpdates()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending() with { Category = "nieuw-programma" });
        var manager = TestTokens.Karin();
        var path = Requests + "/" + AccessRequests.Id;

        using var list = await host.SendWithTokenAsync(HttpMethod.Get, Requests, manager);
        Assert.AreEqual(HttpStatusCode.OK, list.StatusCode);
        Assert.AreEqual("nieuw-programma", (await ApiBody.DataAsync(list))[0].GetProperty("category").GetString());

        using var rejected = await host.SendWithTokenAsync(HttpMethod.Put, path + "/decision", manager,
            """{"outcome":"rejected","comment":"Graag een andere week.","notify":false}""");
        await AssertCategoryAsync(rejected, "nieuw-programma");

        using var detail = await host.SendWithTokenAsync(HttpMethod.Get, path, manager);
        await AssertCategoryAsync(detail, "nieuw-programma");
    }

    private static async Task AssertCategoryAsync(HttpResponseMessage response, string category = "draaidag")
    {
        Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        Assert.AreEqual(category, (await ApiBody.DataAsync(response)).GetProperty("category").GetString());
    }

    private static void AssertNoSideEffects(AccessTestHost host)
    {
        Assert.IsEmpty(host.Cloud.FirestoreCalls);
        Assert.IsEmpty(host.Slots.Reads);
        Assert.IsEmpty(host.Bold.Calls);
        Assert.AreEqual(0, host.Gmail.TokenRequests);
    }

    private static DateTimeOffset Upcoming(DayOfWeek weekday)
    {
        var date = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(7).AddHours(12), TimeSpan.Zero);
        return date.AddDays(((int)weekday - (int)date.DayOfWeek + 7) % 7);
    }

    private static string Submission(DateTimeOffset start, TimeSpan duration, string category)
    {
        var body = AccessTestHost.SubmitJson(start, duration);
        return category.Length == 0 ? body.Replace("\"category\":\"kamp\",", "", StringComparison.Ordinal)
            : body.Replace("\"category\":\"kamp\"", $"\"category\":{category}", StringComparison.Ordinal);
    }
}
