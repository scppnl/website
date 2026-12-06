using System.Net;
using Serilog.Events;
using Scpp.Foundation.Auth.Api.Google;
using Scpp.Foundation.Auth.Api.Sessions;
using Scpp.Foundation.Auth.Api.UnitTests.Testing;

namespace Scpp.Foundation.Auth.Api.UnitTests.Endpoints;

[TestClass]
public sealed class PermissionsFailureTests
{
    [TestMethod]
    [DataRow(HttpStatusCode.Forbidden)]
    [DataRow(HttpStatusCode.TooManyRequests)]
    [DataRow(HttpStatusCode.InternalServerError)]
    public async Task GroupsLookupRejectedAtSignInRefusesTheSignIn(HttpStatusCode status)
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        host.Google.GroupsStatus = status;

        using var response = await host.SignInAsync();

        AssertSignInUnavailable(response);
    }

    [TestMethod]
    public async Task NetworkFailureOfTheGroupsLookupRefusesTheSignIn()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        host.Google.GroupsFailure = new HttpRequestException("connection refused");

        using var response = await host.SignInAsync();

        AssertSignInUnavailable(response);
    }

    [TestMethod]
    public async Task MissingMetadataTokenRefusesTheSignIn()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        host.Google.MetadataStatus = HttpStatusCode.InternalServerError;

        using var response = await host.SignInAsync();

        AssertSignInUnavailable(response);
        Assert.IsEmpty(host.Google.GroupRequests);
    }

    [TestMethod]
    [DataRow(CloudIdentityCall.Lookup)]
    [DataRow(CloudIdentityCall.Get)]
    [DataRow(CloudIdentityCall.List)]
    public async Task EachCloudIdentityCallThatFailsRefusesTheSignIn(CloudIdentityCall call)
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        host.Google.CallStatuses[call] = HttpStatusCode.Forbidden;

        using var response = await host.SignInAsync();

        AssertSignInUnavailable(response);
    }

    [TestMethod]
    public async Task MoreMembersThanTheSafetyLimitFailClosed()
    {
        await using var host = await PermissionHost.StartAsync();
        host.Google.Directory[PermissionHost.BookingsGroup] =
            new(true, Enumerable.Range(0, 11).Select(index => StubMember.User($"person{index}@scpp.nl")));
        host.Google.GroupsPageSize = 1;

        using var response = await host.SignInAsync();

        AssertSignInUnavailable(response);
    }

    [TestMethod]
    public async Task MoreNestedGroupsThanTheSafetyLimitFailClosed()
    {
        await using var host = await PermissionHost.StartAsync();
        var nested = Enumerable.Range(0, 25).Select(index => $"team{index}@scpp.nl").ToArray();
        host.Google.Directory[PermissionHost.BookingsGroup] = new(true, nested.Select(StubMember.Group));
        foreach (var address in nested) {
            host.Google.Directory[address] = new(false, []);
        }

        using var response = await host.SignInAsync();

        AssertSignInUnavailable(response);
    }

    [TestMethod]
    public async Task EachConfiguredGroupHasItsOwnTraversalLimit()
    {
        await using var host = await PermissionHost.StartAsync();
        foreach (var group in new[] { PermissionHost.BookingsGroup, PermissionHost.ContactGroup }) {
            var nested = Enumerable.Range(0, 12).Select(index => $"team{index}-{group}").ToArray();
            host.Google.Directory[group] = new(true, nested.Select(StubMember.Group));
            foreach (var address in nested) {
                host.Google.Directory[address] = new(false, []);
            }
        }

        var cookie = await PermissionHost.SignInAsync(host);

        Assert.IsEmpty(await PermissionHost.PermissionsAsync(host, cookie));
    }

    [TestMethod]
    public async Task GroupsNestedTooDeepFailClosed()
    {
        await using var host = await PermissionHost.StartAsync();
        host.Google.Directory[PermissionHost.BookingsGroup] = new(true, [StubMember.Group("level1@scpp.nl")]);
        for (var level = 1; level <= 6; level++) {
            host.Google.Directory[$"level{level}@scpp.nl"] = new(false, [StubMember.Group($"level{level + 1}@scpp.nl")]);
        }

        host.Google.Directory["level7@scpp.nl"] = new(false, [StubMember.User("member@scpp.nl")]);

        using var response = await host.SignInAsync();

        AssertSignInUnavailable(response);
    }

    [TestMethod]
    [DataRow("groups/../../x")]
    [DataRow("groups/")]
    [DataRow("users/abc")]
    [DataRow("groups/a?b=c")]
    public async Task ResourceNamesOfAnUnexpectedShapeAreNeverUsedInAPath(string name)
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        host.Google.LookupNameOverride = name;

        using var response = await host.SignInAsync();

        AssertSignInUnavailable(response);
        Assert.IsEmpty(host.Google.GroupRequests.Where(request => request.Call != CloudIdentityCall.Lookup));
    }

    [TestMethod]
    public async Task FailedRefreshIsReportedAsUnavailableAndNotRemembered()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        var cookie = await PermissionHost.SignInAsync(host);
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        host.Google.GroupsStatus = HttpStatusCode.InternalServerError;

        using var failed = await host.GetAsync("/auth/session", cookie);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.AreEqual("application/json", failed.Content.Headers.ContentType!.MediaType);
        var error = await ApiBody.ErrorAsync(failed);
        Assert.AreEqual(503, error.GetProperty("status").GetInt32());
        Assert.AreEqual("unavailable", error.GetProperty("code").GetString());
        Assert.AreEqual("Permissions are temporarily unavailable. Please try again.", error.GetProperty("message").GetString());
        host.Google.GroupsStatus = HttpStatusCode.OK;
        CollectionAssert.AreEqual(new[] { "bookings.manage", "contact.read" }, await PermissionHost.PermissionsAsync(host, cookie));
    }

    [TestMethod]
    public async Task RejectedGroupLookupIsLoggedWithTheGoogleCallItsStatusAndGoogleErrorWord()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        host.Google.CallStatuses[CloudIdentityCall.Lookup] = HttpStatusCode.Forbidden;

        using var response = await host.SignInAsync(new IdTokenClaims { Email = "private.person@scpp.nl" });

        AssertSignInUnavailable(response);
        var warning = host.Sink.Events.Single(logEvent => logEvent.MessageTemplate.Text.StartsWith("Google sign-in provider failure", StringComparison.Ordinal));
        Assert.AreEqual(GoogleFailureCategory.ProviderError, Scalar(warning, "FailureCategory"));
        Assert.AreEqual(GoogleOperation.GroupsLookup, Scalar(warning, "GoogleOperation"));
        Assert.AreEqual(403, Scalar(warning, "GoogleStatus"));
        Assert.AreEqual("PERMISSION_DENIED", Scalar(warning, "GoogleErrorStatus"));
        var everything = string.Join('\n', host.Sink.Events.Select(Describe));
        foreach (var secret in new[] { "private.person@scpp.nl", PermissionHost.BookingsGroup, "test-access-token", "private text that is never logged" }) {
            Assert.DoesNotContain(secret, everything);
        }
    }

    [TestMethod]
    public async Task FailureOfAnotherGoogleCallNamesThatCall()
    {
        await using var host = await AuthTestHost.StartAsync();
        host.Google.TokenStatus = HttpStatusCode.InternalServerError;

        await host.SignInAsync();

        var warning = host.Sink.Events.Single(logEvent => logEvent.MessageTemplate.Text.StartsWith("Google sign-in provider failure", StringComparison.Ordinal));
        Assert.AreEqual(GoogleOperation.TokenExchange, Scalar(warning, "GoogleOperation"));
        Assert.AreEqual(500, Scalar(warning, "GoogleStatus"));
    }

    [TestMethod]
    public async Task LookupsNeverLogEmailsGroupsTokensOrQueries()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        var cookie = await PermissionHost.SignInAsync(host, "private.person@scpp.nl");
        await PermissionHost.PermissionsAsync(host, cookie);
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        host.Google.GroupsStatus = HttpStatusCode.InternalServerError;
        using var failed = await host.GetAsync("/auth/session", cookie);

        var warning = host.Sink.Events.Single(logEvent => logEvent.MessageTemplate.Text.StartsWith("Session permissions lookup failed with", StringComparison.Ordinal));
        Assert.AreEqual(LogEventLevel.Warning, warning.Level);
        var everything = string.Join('\n', host.Sink.Events.Select(Describe));
        foreach (var secret in new[] { "private.person@scpp.nl", PermissionHost.BookingsGroup, "test-access-token", "groupKey", "private text that is never logged", "bookings.manage" }) {
            Assert.DoesNotContain(secret, everything);
        }
    }

    private static void AssertSignInUnavailable(HttpResponseMessage response)
    {
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.IsNull(response.Headers.Location);
        Assert.IsNull(ResponseCookies.Value(response, AuthCookies.Session));
        Assert.IsTrue(ResponseCookies.IsDeleted(response, AuthCookies.Flow));
    }

    private static object? Scalar(LogEvent logEvent, string name) => ((ScalarValue)logEvent.Properties[name]).Value;

    private static string Describe(LogEvent logEvent) =>
        logEvent.RenderMessage() + " " + string.Join(' ', logEvent.Properties.Select(pair => $"{pair.Key}={pair.Value}")) + " " + logEvent.Exception;
}
