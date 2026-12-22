using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Access.Api.Policies;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;
using Serilog.Events;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>What the policy does with a new request before it decides to approve it: refuse, or leave it to the board.</summary>
[TestClass]
public sealed class SubmitUnderPolicyTests
{
    private static async Task AssertLeftToTheBoardAsync(AccessTestHost host, string? json = null)
    {
        Assert.AreEqual("pending", await PolicyScenario.StatusOfAsync(host, json));
        Assert.AreEqual("Nieuwe toegangsaanvraag van Mila Koster", host.Gmail.Mail.Single().Subject);
        Assert.IsEmpty(host.Bold.Shares);
    }

    [TestMethod]
    public async Task ABlockedCategoryIsRefusedBeforeAnythingElseIsLookedAt()
    {
        await using var host = await PolicyScenario.StartAsync(PolicyScenario.Automatic with { Mode = AccessPolicyMode.Block });
        host.Slots.Hold(PolicyScenario.At(4, 6, 9), PolicyScenario.At(4, 6, 17));

        using var response = await PolicyScenario.SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("category-blocked", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.IsEmpty(host.Bold.Calls);
        Assert.IsEmpty(host.Groups.Calls);
        Assert.IsEmpty(host.Gmail.Mail);
    }

    [TestMethod]
    public async Task ARequestIsNotStoredWhenThePolicyCannotBeRead()
    {
        await using var host = await PolicyScenario.StartAsync();
        host.Cloud.Policies.Status = HttpStatusCode.InternalServerError;

        using var response = await PolicyScenario.SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.IsEmpty(host.Bold.Calls);
        Assert.IsEmpty(host.Gmail.Mail);
    }

    [TestMethod]
    public async Task ACategoryWithoutASavedPolicyWorksAsBefore()
    {
        await using var host = await AccessTestHost.StartAsync();

        await AssertLeftToTheBoardAsync(host);

        Assert.IsEmpty(host.Groups.Calls);
        Assert.AreEqual(0, host.Groups.TokenRequests);
    }

    [TestMethod]
    public async Task ACategoryAManagerDecidesAsksGoogleNothing()
    {
        await using var host = await PolicyScenario.StartAsync(PolicyScenario.Automatic with { Mode = AccessPolicyMode.Review });

        await AssertLeftToTheBoardAsync(host);

        Assert.IsEmpty(host.Groups.Calls);
    }

    [TestMethod]
    public async Task ARequestOutsideTheRulesIsNotLookedUpInGoogle()
    {
        await using var host = await PolicyScenario.StartAsync();

        await AssertLeftToTheBoardAsync(host, PolicyScenario.Json(PolicyScenario.At(4, 6, 10), TimeSpan.FromHours(6)));

        Assert.IsEmpty(host.Groups.Calls);
        var logs = host.LogText();
        Assert.Contains("duration", logs);
        Assert.DoesNotContain(PolicyScenario.Group, logs);
        Assert.DoesNotContain("Mila", logs);
    }

    [TestMethod]
    public async Task SomebodyOutsideTheGroupsIsLeftToTheBoard()
    {
        await using var host = await PolicyScenario.StartAsync(PolicyScenario.Automatic with { Groups = ["bestuur@scpp.nl"] });
        host.Groups.Add("bestuur@scpp.nl", "karin@scpp.nl");

        await AssertLeftToTheBoardAsync(host);

        Assert.Contains("group-ineligible", host.LogText());
    }

    [TestMethod]
    [DataRow("error")]
    [DataRow("network")]
    [DataRow("slow")]
    public async Task GoogleFailingLeavesTheDecisionToTheBoardWithOneWarning(string failure)
    {
        await using var host = await PolicyScenario.StartAsync(configure: builder =>
            builder.Services.AddSingleton(new PolicyBudgets(TimeSpan.FromMilliseconds(200))));
        if (failure == "error") {
            host.Groups.Status = HttpStatusCode.InternalServerError;
        } else if (failure == "network") {
            host.Groups.Failure = new HttpRequestException("down");
        } else {
            host.Groups.BeforeAnswerAsync = token => Task.Delay(Timeout.Infinite, token);
        }

        await AssertLeftToTheBoardAsync(host);

        var warning = host.Sink.Events.Single(logEvent => logEvent.Level >= LogEventLevel.Warning);
        Assert.Contains("the board decides", warning.MessageTemplate.Text);
        Assert.DoesNotContain("@", warning.RenderMessage());
    }

    [TestMethod]
    public async Task GoogleAndBoldAreAskedAtTheSameTime()
    {
        await using var host = await PolicyScenario.StartAsync();
        var googleAsked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var boldAsked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Groups.BeforeAnswerAsync = async _ => {
            googleAsked.TrySetResult();
            await boldAsked.Task.WaitAsync(TimeSpan.FromSeconds(3), CancellationToken.None);
        };
        host.Bold.BeforeUserSearchAsync = async () => {
            boldAsked.TrySetResult();
            await googleAsked.Task.WaitAsync(TimeSpan.FromSeconds(3));
        };

        Assert.AreEqual("approved", await PolicyScenario.StatusOfAsync(host));
    }

    [TestMethod]
    public async Task ARequesterBoldDoesNotKnowIsStillRefused()
    {
        await using var host = await PolicyScenario.StartAsync();
        host.Bold.RemoveUsers();

        using var response = await PolicyScenario.SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.IsEmpty(host.Gmail.Mail);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task WithoutOneBoldUserNothingIsApproved(bool unreachable)
    {
        await using var host = await PolicyScenario.StartAsync();
        if (unreachable) {
            host.Bold.Unreachable = true;
        } else {
            host.Bold.AddUser(PolicyScenario.Requester, 5999);
        }

        await AssertLeftToTheBoardAsync(host);

        Assert.Contains("bold-user", host.LogText());
    }

    [TestMethod]
    public async Task APolicyChangedWhileTheRequestWasBeingCheckedIsNotPassedBy()
    {
        await using var host = await PolicyScenario.StartAsync();
        host.Bold.BeforeUserSearchAsync = () => {
            host.Cloud.Policies.Seed(AccessRequestCategory.Other, PolicyScenario.Automatic with { MonthlyLimit = 9 });
            return Task.CompletedTask;
        };

        await AssertLeftToTheBoardAsync(host);

        Assert.Contains("policy-changed", host.LogText());
    }

    [TestMethod]
    public async Task APolicySavedBetweenTheReadAndTheCommitMakesTheTransactionStartAgain()
    {
        await using var host = await PolicyScenario.StartAsync();
        var commits = 0;
        host.Cloud.BeforeCommitAsync = () => {
            if (Interlocked.Increment(ref commits) == 1) {
                host.Cloud.Policies.Seed(AccessRequestCategory.Other, PolicyScenario.Automatic with { Mode = AccessPolicyMode.Block });
            }

            return Task.CompletedTask;
        };

        await AssertLeftToTheBoardAsync(host);

        Assert.AreEqual(2, host.Cloud.TransactionsBegun);
        Assert.AreEqual(1, host.Cloud.Writes);
    }
}
