using Scpp.Foundation.Access.Api.Policies;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>A member of a group, an automatic rule for the category <c>overig</c>, and requests that rule allows.</summary>
internal static class PolicyScenario
{
    internal const string Group = "leiding@scpp.nl";
    internal const string Requester = "mila@scpp.nl";
    internal const string RequesterName = "Mila Koster";

    /// <summary>Always ahead of the clock, and within the two years a request may be made for.</summary>
    internal static readonly int Year = DateTime.UtcNow.Year + 1;

    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    internal static AccessPolicyRules Automatic => new()
    {
        Mode = AccessPolicyMode.Auto,
        Groups = [Group],
        MonthlyLimit = 2,
        Days = [0, 1, 2, 3, 4, 5, 6],
        Start = 9 * 60,
        End = 17 * 60,
        MaximumDuration = 4 * 60,
        Locks = [AccessLockId.FrontDoorLargeBuilding, AccessLockId.FrontDoorSmallBuilding],
        AllowOvernight = false,
    };

    internal static string Token => TestTokens.Create(new TokenSpec { Email = Requester, Name = RequesterName });

    internal static async Task<AccessTestHost> StartAsync(
        AccessPolicyRules? rules = null, Action<Microsoft.AspNetCore.Builder.WebApplicationBuilder>? configure = null)
    {
        var host = await AccessTestHost.StartAsync(configure);
        host.Cloud.Policies.Seed(AccessRequestCategory.Other, rules ?? Automatic);
        host.Groups.Add(Group, Requester);
        return host;
    }

    /// <summary>A moment in Amsterdam in <see cref="Year"/>, as UTC.</summary>
    internal static DateTimeOffset At(int month, int day, int hour, int minute = 0)
    {
        var local = new DateTime(Year, month, day, hour, minute, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Amsterdam.GetUtcOffset(local)).ToUniversalTime();
    }

    internal static string Json(DateTimeOffset start, TimeSpan duration, string category = "overig") =>
        $$"""{"category":"{{category}}","locks":["voordeur-grote-gebouw"],"start":"{{AccessTestHost.Instant(start)}}","end":"{{AccessTestHost.Instant(start + duration)}}","reason":"{{AccessTestHost.Reason}}"}""";

    internal static Task<HttpResponseMessage> SubmitAsync(AccessTestHost host, string? json = null, string? token = null) =>
        host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", token ?? Token, json ?? Json(At(4, 6, 10), TimeSpan.FromHours(2)));

    /// <summary>Submits and returns the status of the request that was created.</summary>
    internal static async Task<string> StatusOfAsync(AccessTestHost host, string? json = null)
    {
        using var response = await SubmitAsync(host, json);
        Assert.AreEqual(System.Net.HttpStatusCode.Created, response.StatusCode);
        return (await ApiBody.DataAsync(response)).GetProperty("status").GetString()!;
    }
}
