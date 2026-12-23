using System.Globalization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>A request is only approved by the policy while the requester is under the limit of its category for the month.</summary>
[TestClass]
public sealed class MonthLimitTests
{
    private const string Category = "overig";

    private static AccessRequestRecord Approved(string id, DateTimeOffset start, string category = Category, string requester = PolicyScenario.Requester)
    {
        var approved = AccessRequests.Decided(AccessDecisionOutcome.Approved, id: id, start: start);
        return approved with { Requester = new(requester, "Mila Koster"), Category = category };
    }

    private static async Task<string> SubmitWithOnePlaceAsync(AccessRequestRecord earlier, DateTimeOffset? start = null)
    {
        await using var host = await PolicyScenario.StartAsync(PolicyScenario.Automatic with { MonthlyLimit = 1 });
        host.Cloud.Seed(earlier);

        return await PolicyScenario.StatusOfAsync(host, PolicyScenario.Json(start ?? PolicyScenario.At(4, 6, 10), TimeSpan.FromHours(2)));
    }

    [TestMethod]
    public async Task ApprovalsByManagersAndByThePolicyBothCount()
    {
        await using var host = await PolicyScenario.StartAsync();
        host.Cloud.Seed(Approved("manager", PolicyScenario.At(4, 20, 10)));

        Assert.AreEqual("approved", await PolicyScenario.StatusOfAsync(host));
        Assert.AreEqual("pending", await PolicyScenario.StatusOfAsync(host));
        Assert.Contains("month-limit", host.LogText());
    }

    [TestMethod]
    public async Task ARequestThatIsNotApprovedDoesNotCount()
    {
        var start = PolicyScenario.At(4, 20, 10);

        Assert.AreEqual("approved", await SubmitWithOnePlaceAsync(AccessRequests.Pending("pending", start: start) with { Category = Category }));
        Assert.AreEqual("approved", await SubmitWithOnePlaceAsync(
            AccessRequests.Decided(AccessDecisionOutcome.Rejected, id: "rejected", start: start) with { Category = Category }));
    }

    [TestMethod]
    public async Task AnotherCategoryRequesterOrAnExpiredRequestDoesNotCount()
    {
        var start = PolicyScenario.At(4, 20, 10);

        Assert.AreEqual("approved", await SubmitWithOnePlaceAsync(Approved("category", start, "kamp")));
        Assert.AreEqual("approved", await SubmitWithOnePlaceAsync(Approved("requester", start, requester: "daan@scpp.nl")));
        Assert.AreEqual("approved", await SubmitWithOnePlaceAsync(Approved("expired", start) with { ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1) }));
        Assert.AreEqual("pending", await SubmitWithOnePlaceAsync(Approved("counts", start)));
    }

    // Summer time: April begins in Amsterdam at 22:00 UTC on 31 March. Winter time: February begins at 23:00 UTC on 31 January.
    [TestMethod]
    [DataRow("03-31T22:00:00", 4, "pending")]
    [DataRow("03-31T21:59:00", 4, "approved")]
    [DataRow("04-30T21:59:00", 4, "pending")]
    [DataRow("04-30T22:00:00", 4, "approved")]
    [DataRow("01-31T23:00:00", 2, "pending")]
    [DataRow("01-31T22:59:00", 2, "approved")]
    public async Task TheMonthIsTheOneInAmsterdam(string earlierStartUtc, int month, string expected)
    {
        var earlier = DateTimeOffset.Parse($"{PolicyScenario.Year}-{earlierStartUtc}Z", CultureInfo.InvariantCulture);

        Assert.AreEqual(expected, await SubmitWithOnePlaceAsync(Approved("earlier", earlier), PolicyScenario.At(month, 15, 10)));
    }

    [TestMethod]
    public async Task TheSameMonthOfAnotherYearDoesNotCount()
    {
        Assert.AreEqual("approved", await SubmitWithOnePlaceAsync(Approved("earlier", PolicyScenario.At(4, 20, 10).AddYears(1))));
    }

    [TestMethod]
    public async Task TwoRequestsAtOnceCannotBothTakeTheLastPlace()
    {
        await using var host = await PolicyScenario.StartAsync(PolicyScenario.Automatic with { MonthlyLimit = 1 });
        var arrived = 0;
        var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Both have counted before either commits.
        host.Cloud.BeforeCommitAsync = async () => {
            if (Interlocked.Increment(ref arrived) == 2) {
                both.TrySetResult();
            }

            await both.Task.WaitAsync(TimeSpan.FromSeconds(5));
        };

        // The approved request waits for its locks until the other is stored: every change to it would abort the other's retry, and
        // after a few of those the API gives up.
        var otherStored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Bold.BeforeCreateAsync = () => otherStored.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Task<string>[] requests = [PolicyScenario.StatusOfAsync(host), PolicyScenario.StatusOfAsync(host)];
        var first = await await Task.WhenAny(requests);
        otherStored.TrySetResult();
        var statuses = await Task.WhenAll(requests);

        Assert.AreEqual("pending", first, "the approved request is still waiting for its locks");
        CollectionAssert.AreEquivalent(new[] { "approved", "pending" }, statuses);
        Assert.AreEqual(3, host.Cloud.TransactionsBegun, "one of the two started again");
        Assert.AreEqual(1, host.Bold.Shares.Count);
    }
}
