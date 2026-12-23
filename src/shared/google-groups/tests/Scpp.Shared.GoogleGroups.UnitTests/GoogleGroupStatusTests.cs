using System.Net;
using Scpp.Shared.GoogleGroups.UnitTests.Testing;

namespace Scpp.Shared.GoogleGroups.UnitTests;

[TestClass]
public sealed class GoogleGroupStatusTests
{
    private const string Group = "leiding@scpp.nl";

    [TestMethod]
    [DataRow(true, GoogleGroupStatus.Usable)]
    [DataRow(false, GoogleGroupStatus.NoSecurityLabel)]
    public async Task TheSecurityLabelDecidesWhetherAGroupCanBeUsed(bool security, GoogleGroupStatus expected)
    {
        using var host = new GroupsHost();
        host.Google.Add(Group, security);

        Assert.AreEqual(expected, await host.Client.GetStatusAsync(Group, default));

        Assert.IsEmpty(host.Google.Calls.Where(call => call.StartsWith("list", StringComparison.Ordinal)), "members are not read");
    }

    [TestMethod]
    public async Task AnUnknownGroupIsNotFound()
    {
        using var host = new GroupsHost();

        Assert.AreEqual(GoogleGroupStatus.NotFound, await host.Client.GetStatusAsync(Group, default));
    }

    [TestMethod]
    public async Task AGroupThatCanBeLookedUpButNotFetchedIsNotFound()
    {
        using var host = new GroupsHost();
        host.Google.Add(Group, true);
        host.Google.CallStatuses["get"] = HttpStatusCode.NotFound;

        Assert.AreEqual(GoogleGroupStatus.NotFound, await host.Client.GetStatusAsync(Group, default));
    }

    [TestMethod]
    [DataRow("lookup")]
    [DataRow("get")]
    public async Task AForbiddenGroupCallMeansNotReadable(string call)
    {
        using var host = new GroupsHost();
        host.Google.Add(Group, true);
        host.Google.CallStatuses[call] = HttpStatusCode.Forbidden;

        Assert.AreEqual(GoogleGroupStatus.NotReadable, await host.Client.GetStatusAsync(Group, default));
    }

    [TestMethod]
    [DataRow(HttpStatusCode.Unauthorized)]
    [DataRow(HttpStatusCode.TooManyRequests)]
    [DataRow(HttpStatusCode.InternalServerError)]
    public async Task AnyOtherRefusalIsAFailure(HttpStatusCode status)
    {
        using var host = new GroupsHost();
        host.Google.CallStatuses["lookup"] = status;

        var failure = await Assert.ThrowsExactlyAsync<GoogleGroupsException>(() => host.Client.GetStatusAsync(Group, default));

        Assert.AreEqual((int)status, failure.StatusCode);
    }

    [TestMethod]
    public async Task AForbiddenTokenIsAFailureAndNotAnAnswerAboutTheGroup()
    {
        using var host = new GroupsHost();
        host.Google.MetadataStatus = HttpStatusCode.Forbidden;

        var failure = await Assert.ThrowsExactlyAsync<GoogleGroupsException>(() => host.Client.GetStatusAsync(Group, default));

        Assert.AreEqual(GoogleGroupsOperation.MetadataToken, failure.Operation);
    }

    [TestMethod]
    public async Task ANetworkFailureIsAFailure()
    {
        using var host = new GroupsHost();
        host.Google.Failure = new HttpRequestException("down");

        var failure = await Assert.ThrowsExactlyAsync<GoogleGroupsException>(() => host.Client.GetStatusAsync(Group, default));

        Assert.AreEqual(GoogleGroupsFailureCategory.Network, failure.Category);
    }

    [TestMethod]
    public async Task TheTokenHasTheReadOnlyGroupsScopeAndIsReused()
    {
        using var host = new GroupsHost();

        await host.Client.GetStatusAsync(Group, default);
        await host.Client.GetStatusAsync(Group, default);

        Assert.AreEqual("https://www.googleapis.com/auth/cloud-identity.groups.readonly", host.Google.Scopes.Single());
    }
}
