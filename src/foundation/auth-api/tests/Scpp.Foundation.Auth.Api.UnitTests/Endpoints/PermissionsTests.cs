using System.Net;
using Scpp.Foundation.Auth.Api.UnitTests.Testing;

namespace Scpp.Foundation.Auth.Api.UnitTests.Endpoints;

[TestClass]
public sealed class PermissionsTests
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    [TestMethod]
    public async Task WithoutConfiguredPermissionsGoogleIsNeverAsked()
    {
        await using var host = await AuthTestHost.StartAsync();
        host.Google.Groups = [PermissionHost.BookingsGroup];

        var cookie = await PermissionHost.SignInAsync(host);
        using var response = await host.GetAsync("/auth/session", cookie);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var body = await ApiBody.DataAsync(response);
        Assert.AreEqual(0, body.GetProperty("permissions").GetArrayLength());
        Assert.IsEmpty(host.Google.MetadataRequests);
        Assert.IsEmpty(host.Google.GroupRequests);
    }

    [TestMethod]
    public async Task MembersGetEveryPermissionOfTheirGroupsSortedByName()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        var cookie = await PermissionHost.SignInAsync(host);

        var permissions = await PermissionHost.PermissionsAsync(host, cookie);

        CollectionAssert.AreEqual(new[] { "bookings.manage", "contact.read" }, permissions);
    }

    [TestMethod]
    public async Task OneGroupMayGrantOnlyPartOfThePermissions()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.ContactGroup);
        var cookie = await PermissionHost.SignInAsync(host);

        var permissions = await PermissionHost.PermissionsAsync(host, cookie);

        CollectionAssert.AreEqual(new[] { "contact.read" }, permissions);
    }

    [TestMethod]
    public async Task GroupAddressesAreMatchedWithoutRegardToCase()
    {
        await using var host = await PermissionHost.StartAsync("Website-Contact@SCPP.nl");
        var cookie = await PermissionHost.SignInAsync(host);

        var permissions = await PermissionHost.PermissionsAsync(host, cookie);

        CollectionAssert.AreEqual(new[] { "contact.read" }, permissions);
    }

    [TestMethod]
    public async Task GroupsThatGrantNothingAreIgnored()
    {
        await using var host = await PermissionHost.StartAsync("mailing-list@scpp.nl");
        var cookie = await PermissionHost.SignInAsync(host);

        Assert.IsEmpty(await PermissionHost.PermissionsAsync(host, cookie));
    }

    [TestMethod]
    public async Task GroupsThatDoNotExistGrantNothing()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        host.Google.GroupsStatus = HttpStatusCode.NotFound;
        var cookie = await PermissionHost.SignInAsync(host);

        Assert.IsEmpty(await PermissionHost.PermissionsAsync(host, cookie));
    }

    [TestMethod]
    public async Task UserWhoIsNotAMemberHasNoPermissions()
    {
        await using var host = await PermissionHost.StartAsync();
        host.Google.Directory[PermissionHost.BookingsGroup] = new(true, [StubMember.User("someone.else@scpp.nl")]);
        var cookie = await PermissionHost.SignInAsync(host);

        Assert.IsEmpty(await PermissionHost.PermissionsAsync(host, cookie));
    }

    [TestMethod]
    public async Task MembersAreMatchedWithoutRegardToCase()
    {
        await using var host = await PermissionHost.StartAsync();
        host.Google.Directory[PermissionHost.ContactGroup] = new(true, [StubMember.User("MEMBER@SCPP.NL")]);
        var cookie = await PermissionHost.SignInAsync(host);

        CollectionAssert.AreEqual(new[] { "contact.read" }, await PermissionHost.PermissionsAsync(host, cookie));
    }

    [TestMethod]
    public async Task MemberOfANestedGroupHoldsThePermissionsOfTheOuterGroup()
    {
        await using var host = await PermissionHost.StartAsync();
        host.Google.Directory[PermissionHost.BookingsGroup] = new(true, [StubMember.Group("team@scpp.nl")]);
        host.Google.Directory["team@scpp.nl"] = new(false, [StubMember.Group("board@scpp.nl")]);
        host.Google.Directory["board@scpp.nl"] = new(false, [StubMember.User("member@scpp.nl")]);
        var cookie = await PermissionHost.SignInAsync(host);

        CollectionAssert.AreEqual(new[] { "bookings.manage", "contact.read" }, await PermissionHost.PermissionsAsync(host, cookie));
    }

    [TestMethod]
    public async Task GroupsThatContainEachOtherAreReadOnce()
    {
        await using var host = await PermissionHost.StartAsync();
        host.Google.Directory[PermissionHost.BookingsGroup] = new(true, [StubMember.Group("team@scpp.nl")]);
        host.Google.Directory["team@scpp.nl"] = new(false, [StubMember.Group(PermissionHost.BookingsGroup), StubMember.User("member@scpp.nl")]);
        var cookie = await PermissionHost.SignInAsync(host);

        CollectionAssert.AreEqual(new[] { "bookings.manage", "contact.read" }, await PermissionHost.PermissionsAsync(host, cookie));
        Assert.AreEqual(2, host.Google.GroupRequests.Count(request => request.Call == CloudIdentityCall.List));
    }

    [TestMethod]
    public async Task ConfiguredGroupWithoutTheSecurityLabelGrantsNothing()
    {
        await using var host = await PermissionHost.StartAsync();
        host.Google.Directory[PermissionHost.BookingsGroup] = new(false, [StubMember.User("member@scpp.nl")]);
        var cookie = await PermissionHost.SignInAsync(host);

        Assert.IsEmpty(await PermissionHost.PermissionsAsync(host, cookie));
        Assert.IsEmpty(host.Google.GroupRequests.Where(request => request.Call == CloudIdentityCall.List));
    }

    [TestMethod]
    public async Task NestedGroupsDoNotNeedTheSecurityLabel()
    {
        await using var host = await PermissionHost.StartAsync();
        host.Google.Directory[PermissionHost.ContactGroup] = new(true, [StubMember.Group("mailing-list@scpp.nl")]);
        host.Google.Directory["mailing-list@scpp.nl"] = new(false, [StubMember.User("member@scpp.nl")]);
        var cookie = await PermissionHost.SignInAsync(host);

        CollectionAssert.AreEqual(new[] { "contact.read" }, await PermissionHost.PermissionsAsync(host, cookie));
    }

    [TestMethod]
    public async Task NestedGroupThatIsUnknownToGoogleIsSkipped()
    {
        await using var host = await PermissionHost.StartAsync();
        host.Google.Directory[PermissionHost.ContactGroup] = new(true, [StubMember.Group("elsewhere@other.example"), StubMember.User("member@scpp.nl")]);
        var cookie = await PermissionHost.SignInAsync(host);

        CollectionAssert.AreEqual(new[] { "contact.read" }, await PermissionHost.PermissionsAsync(host, cookie));
    }

    [TestMethod]
    public async Task LookupReadsTheConfiguredGroupsWithTheServiceAccountToken()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);

        await PermissionHost.SignInAsync(host);

        var metadata = host.Google.MetadataRequests.Single();
        Assert.AreEqual("https://www.googleapis.com/auth/cloud-identity.groups.readonly", metadata.Scopes);
        Assert.AreEqual("Google", metadata.MetadataFlavor);
        var requests = host.Google.GroupRequests.ToArray();
        CollectionAssert.AreEquivalent(
            new[] { PermissionHost.BookingsGroup, PermissionHost.ContactGroup },
            requests.Where(request => request.Call == CloudIdentityCall.Lookup).Select(request => request.Target).ToArray());
        Assert.IsTrue(requests.All(request => request.Authorization == "Bearer test-access-token"));
        Assert.IsTrue(requests.Any(request => request.Call == CloudIdentityCall.Get && request.Target == "groups/website-bookings-scpp-nl"));
        Assert.IsTrue(requests.Any(request => request.Call == CloudIdentityCall.List && request.Target == "groups/website-bookings-scpp-nl"));
    }

    [TestMethod]
    [DataRow("o'brien@scpp.nl")]
    [DataRow("back\\slash@scpp.nl")]
    public async Task TheEmailIsNeverSentToGoogle(string email)
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);

        var cookie = await PermissionHost.SignInAsync(host, email);

        CollectionAssert.AreEqual(new[] { "bookings.manage", "contact.read" }, await PermissionHost.PermissionsAsync(host, cookie));
        Assert.IsFalse(host.Google.GroupRequests.Any(request => request.Url.Contains("brien", StringComparison.Ordinal) || request.Url.Contains("slash", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task EveryPageOfMembersIsRead()
    {
        await using var host = await PermissionHost.StartAsync();
        host.Google.Directory[PermissionHost.ContactGroup] = new(true,
            [StubMember.User("one@scpp.nl"), StubMember.User("two@scpp.nl"), StubMember.User("member@scpp.nl")]);
        host.Google.GroupsPageSize = 1;

        var cookie = await PermissionHost.SignInAsync(host);

        CollectionAssert.AreEqual(new[] { "contact.read" }, await PermissionHost.PermissionsAsync(host, cookie));
        CollectionAssert.AreEqual(
            new string?[] { null, "1", "2" },
            host.Google.GroupRequests.Where(request => request is { Call: CloudIdentityCall.List, Target: "groups/website-contact-scpp-nl" })
                .Select(request => request.PageToken).ToArray());
    }

    [TestMethod]
    public async Task GroupsAreReusedUntilTheLifetimeEnds()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        var cookie = await PermissionHost.SignInAsync(host);

        await PermissionHost.PermissionsAsync(host, cookie);
        host.Clock.Advance(Lifetime - TimeSpan.FromSeconds(1));
        await PermissionHost.PermissionsAsync(host, cookie);
        Assert.AreEqual(1, host.Google.LookupsOf(PermissionHost.BookingsGroup));

        host.Clock.Advance(TimeSpan.FromSeconds(1));
        await PermissionHost.PermissionsAsync(host, cookie);
        Assert.AreEqual(2, host.Google.LookupsOf(PermissionHost.BookingsGroup));
    }

    [TestMethod]
    public async Task RemovalFromAGroupTakesEffectWhenTheLifetimeEnds()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        var cookie = await PermissionHost.SignInAsync(host);
        host.Google.Groups = [];

        CollectionAssert.AreEqual(new[] { "bookings.manage", "contact.read" }, await PermissionHost.PermissionsAsync(host, cookie));
        host.Clock.Advance(Lifetime);

        Assert.IsEmpty(await PermissionHost.PermissionsAsync(host, cookie));
    }

    [TestMethod]
    public async Task SigningInAgainAsksGoogleEvenWhenTheGroupsAreStillRemembered()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        await PermissionHost.SignInAsync(host);
        host.Google.Groups = [PermissionHost.ContactGroup];

        var cookie = await PermissionHost.SignInAsync(host);

        CollectionAssert.AreEqual(new[] { "contact.read" }, await PermissionHost.PermissionsAsync(host, cookie));
        Assert.AreEqual(2, host.Google.LookupsOf(PermissionHost.ContactGroup));
    }

    [TestMethod]
    public async Task AccessTokenIsReusedWhileItIsValid()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        var cookie = await PermissionHost.SignInAsync(host);
        host.Clock.Advance(Lifetime);

        await PermissionHost.PermissionsAsync(host, cookie);

        Assert.AreEqual(2, host.Google.LookupsOf(PermissionHost.BookingsGroup));
        Assert.HasCount(1, host.Google.MetadataRequests);
    }

    [TestMethod]
    public async Task AccessTokenIsReplacedBeforeItExpires()
    {
        await using var host = await PermissionHost.StartAsync(PermissionHost.BookingsGroup);
        host.Google.MetadataExpiresIn = 120;
        var cookie = await PermissionHost.SignInAsync(host);
        host.Clock.Advance(Lifetime);

        await PermissionHost.PermissionsAsync(host, cookie);

        Assert.HasCount(2, host.Google.MetadataRequests);
    }
}
