using System.Net;
using Scpp.Shared.GoogleGroups.UnitTests.Testing;

namespace Scpp.Shared.GoogleGroups.UnitTests;

[TestClass]
public sealed class GoogleGroupsMembershipTests
{
    private const string Email = "member@scpp.nl";
    private const string Leaders = "leiding@scpp.nl";
    private const string Board = "bestuur@scpp.nl";

    [TestMethod]
    public async Task EveryConfiguredSecurityGroupWithTheMemberIsReturned()
    {
        using var host = new GroupsHost();
        host.Google.Add(Leaders, true, Email);
        host.Google.Add(Board, true, "group:team@scpp.nl");
        host.Google.Add("team@scpp.nl", false, Email.ToUpperInvariant());

        var groups = await host.Client.GetSecurityGroupsAsync(Email, new HashSet<string> { Leaders, Board }, default);

        CollectionAssert.AreEquivalent(new[] { Leaders, Board }, groups.ToArray());
    }

    [TestMethod]
    public async Task AnyStopsAtTheFirstGroupThatContainsTheAddress()
    {
        using var host = new GroupsHost();
        host.Google.Add(Leaders, true, Email);
        host.Google.Add(Board, true, Email);

        Assert.IsTrue(await host.Client.IsMemberOfAnyAsync(Email, [Leaders, Board], default));

        Assert.IsEmpty(host.Google.Calls.Where(call => call.EndsWith(Board, StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task AnyGoesOnToTheNextGroupAndSaysNoWhenNoneContainsTheAddress()
    {
        using var host = new GroupsHost();
        host.Google.Add(Leaders, true, "other@scpp.nl");
        host.Google.Add(Board, true, Email);

        Assert.IsTrue(await host.Client.IsMemberOfAnyAsync(Email, [Leaders, Board], default));
        Assert.IsFalse(await host.Client.IsMemberOfAnyAsync(Email, [Leaders, "unknown@scpp.nl"], default));
    }

    [TestMethod]
    public async Task AnyIgnoresAGroupWithoutTheSecurityLabel()
    {
        using var host = new GroupsHost();
        host.Google.Add(Leaders, false, Email);

        Assert.IsFalse(await host.Client.IsMemberOfAnyAsync(Email, [Leaders], default));

        Assert.IsEmpty(host.Google.Calls.Where(call => call.StartsWith("list", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task NoGroupsMakeNoCalls()
    {
        using var host = new GroupsHost();

        Assert.IsFalse(await host.Client.IsMemberOfAnyAsync(Email, [], default));
        Assert.IsEmpty(await host.Client.GetSecurityGroupsAsync(Email, new HashSet<string>(), default));

        Assert.IsEmpty(host.Google.Scopes);
        Assert.IsEmpty(host.Google.Calls);
    }

    [TestMethod]
    [DataRow("lookup", GoogleGroupsOperation.GroupsLookup)]
    [DataRow("get", GoogleGroupsOperation.GroupsGet)]
    [DataRow("list", GoogleGroupsOperation.MembershipsList)]
    public async Task AnyRefusedCallFailsWithoutTextFromTheAnswer(string call, GoogleGroupsOperation operation)
    {
        using var host = new GroupsHost();
        host.Google.Add(Leaders, true, Email);
        host.Google.CallStatuses[call] = HttpStatusCode.Forbidden;

        var failure = await Assert.ThrowsExactlyAsync<GoogleGroupsException>(() => host.Client.IsMemberOfAnyAsync(Email, [Leaders], default));

        Assert.AreEqual(GoogleGroupsFailureCategory.ProviderError, failure.Category);
        Assert.AreEqual(operation, failure.Operation);
        Assert.AreEqual(403, failure.StatusCode);
        Assert.AreEqual("PERMISSION_DENIED", failure.ErrorStatus);
        Assert.DoesNotContain("private text", failure.ToString());
    }

    [TestMethod]
    public async Task ALoopOfNestedGroupsEnds()
    {
        using var host = new GroupsHost();
        host.Google.Add(Leaders, true, "group:team@scpp.nl");
        host.Google.Add("team@scpp.nl", false, "group:" + Leaders);

        Assert.IsFalse(await host.Client.IsMemberOfAnyAsync(Email, [Leaders], default));
    }

    [TestMethod]
    public async Task GroupsNestedTooDeepFail()
    {
        using var host = new GroupsHost();
        host.Google.Add(Leaders, true, "group:level1@scpp.nl");
        for (var level = 1; level <= 6; level++) {
            host.Google.Add($"level{level}@scpp.nl", false, $"group:level{level + 1}@scpp.nl");
        }

        var failure = await Assert.ThrowsExactlyAsync<GoogleGroupsException>(() => host.Client.IsMemberOfAnyAsync(Email, [Leaders], default));

        Assert.AreEqual(GoogleGroupsFailureCategory.InvalidResponse, failure.Category);
    }

    [TestMethod]
    public async Task ACancelledCallIsNotReportedAsAGoogleFailure()
    {
        using var host = new GroupsHost();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => host.Client.IsMemberOfAnyAsync(Email, [Leaders], cancelled.Token));
    }
}
