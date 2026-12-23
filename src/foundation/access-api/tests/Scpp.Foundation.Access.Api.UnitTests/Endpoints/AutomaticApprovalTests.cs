using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;
using Serilog.Events;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

[TestClass]
public sealed class AutomaticApprovalTests
{
    private static async Task<JsonElement> ApproveAsync(AccessTestHost host)
    {
        using var response = await PolicyScenario.SubmitAsync(host);
        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        return await ApiBody.DataAsync(response);
    }

    /// <summary>The request as a manager reads it, with what the member who submitted it is not told.</summary>
    private static async Task<JsonElement> ReadAsync(AccessTestHost host, string id)
    {
        using var response = await host.SendWithTokenAsync(HttpMethod.Get, $"/access/requests/{id}", TestTokens.Karin());
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return await ApiBody.DataAsync(response);
    }

    private static SentMail[] MailTo(AccessTestHost host, string address) => [.. host.Gmail.Mail.Where(mail => mail.To.Contains(address))];

    [TestMethod]
    public async Task ARequestInsideTheRulesIsApprovedAndItsLocksAreShared()
    {
        await using var host = await PolicyScenario.StartAsync();

        var created = await ApproveAsync(host);

        var id = created.GetProperty("id").GetString()!;
        Assert.AreEqual("approved", created.GetProperty("status").GetString());
        var decision = created.GetProperty("decision");
        Assert.IsTrue(decision.GetProperty("automatic").GetBoolean());
        Assert.AreEqual("approved", decision.GetProperty("outcome").GetString());
        Assert.IsTrue(decision.GetProperty("notified").GetBoolean());
        Assert.IsFalse(decision.TryGetProperty("by", out _), "the member is not told who decided");
        Assert.IsFalse(decision.TryGetProperty("comment", out _));
        Assert.IsFalse(created.TryGetProperty("history", out _));
        var managed = await ReadAsync(host, id);
        var recorded = managed.GetProperty("decision");
        Assert.AreEqual("", recorded.GetProperty("comment").GetString());
        Assert.AreEqual(AccessTestHost.From, recorded.GetProperty("by").GetProperty("email").GetString());
        Assert.AreEqual("Toegangsbeleid", recorded.GetProperty("by").GetProperty("name").GetString());
        var history = managed.GetProperty("history").EnumerateArray().ToArray();
        Assert.HasCount(2, history);
        Assert.IsFalse(history[0].TryGetProperty("automatic", out _), "left out when not automatic");
        Assert.AreEqual("approved", history[1].GetProperty("event").GetString());
        Assert.IsTrue(history[1].GetProperty("automatic").GetBoolean());
        var shared = created.GetProperty("lockAccess").GetProperty("locks").EnumerateArray().Single();
        Assert.AreEqual("granted", shared.GetProperty("state").GetString());
        Assert.AreEqual(5001, host.Bold.Shares.Single().UserId);
        Assert.AreEqual(host.Cloud.Revision(id), created.GetProperty("revision").GetString(), "the response holds the latest version");
        var stored = host.Cloud.Stored(id)!;
        Assert.IsTrue(stored.Decision!.Automatic);
        Assert.IsTrue(stored.History[1].Automatic);
        Assert.AreEqual(5001, stored.LockAccess!.BoldUserId);
    }

    [TestMethod]
    public async Task TheRequesterAndTheBoardAreMailed()
    {
        await using var host = await PolicyScenario.StartAsync();

        await ApproveAsync(host);

        Assert.HasCount(2, host.Gmail.Mail);
        var requester = MailTo(host, PolicyScenario.Requester).Single();
        Assert.Contains("Automatisch goedgekeurd volgens het toegangsbeleid.", requester.Body);
        Assert.DoesNotContain("Besloten door", requester.Body);
        var board = MailTo(host, AccessTestHost.BoardTo).Single();
        Assert.AreEqual("Toegangsaanvraag van Mila Koster automatisch goedgekeurd", board.Subject);
        Assert.Contains("automatisch goedgekeurd volgens het toegangsbeleid. Je hoeft niets te doen.", board.Body);
        Assert.AreEqual(PolicyScenario.Requester, board.ReplyTo);
    }

    [TestMethod]
    public async Task AManagerCanSeeAndWithdrawAnAutomaticApproval()
    {
        await using var host = await PolicyScenario.StartAsync();
        var id = (await ApproveAsync(host)).GetProperty("id").GetString()!;

        using var withdrawn = await host.SendWithTokenAsync(HttpMethod.Delete, $"/access/requests/{id}/decision", TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.OK, withdrawn.StatusCode);
        var body = await ApiBody.DataAsync(withdrawn);
        Assert.AreEqual("pending", body.GetProperty("status").GetString());
        Assert.IsTrue(body.GetProperty("history")[1].GetProperty("automatic").GetBoolean(), "the history keeps what happened");
        Assert.IsFalse(body.GetProperty("history")[2].TryGetProperty("automatic", out _));
        Assert.IsEmpty(host.Bold.Shares);
    }

    [TestMethod]
    public async Task FailedLocksAreToldToTheBoardAndNotToTheRequester()
    {
        await using var host = await PolicyScenario.StartAsync();
        host.Bold.FailCreates(HttpStatusCode.InternalServerError, HttpStatusCode.InternalServerError);

        var first = await ApproveAsync(host);
        var second = await ApproveAsync(host);

        foreach (var created in new[] { first, second }) {
            Assert.AreEqual("approved", created.GetProperty("status").GetString());
            Assert.AreEqual("failed", created.GetProperty("lockAccess").GetProperty("locks").EnumerateArray().Single().GetProperty("state").GetString());
            Assert.IsFalse(created.GetProperty("decision").GetProperty("notified").GetBoolean());
        }

        Assert.IsEmpty(MailTo(host, PolicyScenario.Requester));
        var board = MailTo(host, AccessTestHost.BoardTo);
        Assert.HasCount(2, board, "every failure is told, also within the hour");
        Assert.AreEqual("Actie nodig: sloten niet ingesteld voor Mila Koster", board[0].Subject);
        Assert.Contains($"{AccessTestHost.ManageUrl}/{first.GetProperty("id").GetString()}", board[0].Body);
        Assert.Contains("Dat mailt niemand: laat het de aanvrager daarna zelf weten, of keur de aanvraag opnieuw goed met e-mail.", board[0].Body);
    }

    [TestMethod]
    public async Task RepeatingTheApprovalAfterTheLocksAreRetriedMailsTheRequesterOnce()
    {
        await using var host = await PolicyScenario.StartAsync();
        host.Bold.FailCreates(HttpStatusCode.InternalServerError);
        var created = await ApproveAsync(host);
        var id = created.GetProperty("id").GetString()!;
        Assert.AreEqual("failed", created.GetProperty("lockAccess").GetProperty("locks")[0].GetProperty("state").GetString());

        using var retried = await host.SendWithTokenAsync(HttpMethod.Put, $"/access/requests/{id}/lock-access", TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.OK, retried.StatusCode);
        var shared = (await ApiBody.DataAsync(retried)).GetProperty("lockAccess").GetProperty("locks").EnumerateArray().Single();
        Assert.AreEqual("granted", shared.GetProperty("state").GetString());
        Assert.IsEmpty(MailTo(host, PolicyScenario.Requester), "the retry of the locks mails nobody");
        var share = host.Bold.Shares.Single();

        using var repeated = await host.SendWithTokenAsync(HttpMethod.Put, $"/access/requests/{id}/decision", TestTokens.Karin(),
            """{"outcome":"approved","comment":"","notify":true}""");

        Assert.AreEqual(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Contains("Automatisch goedgekeurd volgens het toegangsbeleid.", MailTo(host, PolicyScenario.Requester).Single().Body);
        var body = await ApiBody.DataAsync(repeated);
        var decision = body.GetProperty("decision");
        Assert.IsTrue(decision.GetProperty("automatic").GetBoolean());
        Assert.IsTrue(decision.GetProperty("notified").GetBoolean());
        Assert.HasCount(2, body.GetProperty("history").EnumerateArray().ToArray());
        Assert.AreEqual(share.Id, host.Bold.Shares.Single().Id);
    }

    [TestMethod]
    public async Task ADecisionAManagerMakesWhileTheLocksAreBeingSharedIsNotMailedOver()
    {
        await using var host = await PolicyScenario.StartAsync();
        var decided = false;
        host.Bold.BeforeCreateAsync = async () => {
            if (decided) {
                return;
            }

            decided = true;
            var id = host.Cloud.FirestoreCalls.Single(call => call.DocumentId is not null).DocumentId;
            using var rejected = await host.SendWithTokenAsync(HttpMethod.Put, $"/access/requests/{id}/decision", TestTokens.Karin(),
                """{"outcome":"rejected","comment":"Toch niet","notify":false}""");
        };

        var created = await ApproveAsync(host);

        Assert.IsTrue(decided);
        Assert.AreEqual("rejected", created.GetProperty("status").GetString());
        var raw = created.GetRawText();
        foreach (var managers in new[] { "karin@scpp.nl", "Karin", "Toch niet" }) {
            Assert.DoesNotContain(managers, raw);
        }

        Assert.IsFalse(created.TryGetProperty("history", out _));
        var decision = created.GetProperty("decision");
        Assert.AreEqual("rejected", decision.GetProperty("outcome").GetString());
        Assert.IsFalse(decision.GetProperty("notified").GetBoolean());
        Assert.IsFalse(decision.TryGetProperty("automatic", out _));
        var shared = created.GetProperty("lockAccess").GetProperty("locks").EnumerateArray().Single();
        Assert.AreEqual("removed", shared.GetProperty("state").GetString());
        Assert.AreEqual("Toch niet", (await ReadAsync(host, created.GetProperty("id").GetString()!)).GetProperty("decision").GetProperty("comment").GetString());
        Assert.IsEmpty(host.Gmail.Mail);
        Assert.IsEmpty(host.Bold.Shares);
    }

    /// <summary>The form accepts a start of a few minutes ago, so a short period can be over by the time it is sent.</summary>
    [TestMethod]
    public async Task ARequestWhosePeriodHasEndedIsLeftToTheBoard()
    {
        var clock = new FixedAccessClock(PolicyScenario.At(4, 6, 10, 3));
        await using var host = await PolicyScenario.StartAsync(configure: builder => builder.Services.AddSingleton<TimeProvider>(clock));

        var status = await PolicyScenario.StatusOfAsync(host, PolicyScenario.Json(PolicyScenario.At(4, 6, 10), TimeSpan.FromMinutes(2)));

        Assert.AreEqual("pending", status);
        Assert.IsEmpty(host.Bold.Shares);
        var mail = host.Gmail.Mail.Single();
        Assert.Contains(AccessTestHost.BoardTo, mail.To);
        Assert.AreEqual("Nieuwe toegangsaanvraag van Mila Koster", mail.Subject);
        Assert.Contains("period-ended", host.LogText());
    }

    [TestMethod]
    public async Task APeriodThatEndsBeforeTheLocksAreSharedIsMailedToNobody()
    {
        var clock = new FixedAccessClock(PolicyScenario.At(4, 6, 10, 1));
        await using var host = await PolicyScenario.StartAsync(configure: builder => builder.Services.AddSingleton<TimeProvider>(clock));
        // The commit comes after the decision to approve and before the shares.
        host.Cloud.BeforeCommitAsync = () => {
            clock.Now = PolicyScenario.At(4, 6, 10, 3);
            return Task.CompletedTask;
        };

        using var response = await PolicyScenario.SubmitAsync(host, PolicyScenario.Json(PolicyScenario.At(4, 6, 10), TimeSpan.FromMinutes(2)));

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var created = await ApiBody.DataAsync(response);
        var id = created.GetProperty("id").GetString()!;
        Assert.AreEqual("approved", created.GetProperty("status").GetString(), "it was approved while the period still ran");
        Assert.IsFalse(created.GetProperty("decision").GetProperty("notified").GetBoolean());
        Assert.AreEqual("removed", created.GetProperty("lockAccess").GetProperty("locks").EnumerateArray().Single().GetProperty("state").GetString());
        Assert.IsEmpty(host.Gmail.Mail);
        Assert.IsEmpty(host.Bold.Shares);
        var line = host.Sink.Events.Single(logged => logged.MessageTemplate.Text.Contains("its period ended"));
        Assert.AreEqual(LogEventLevel.Information, line.Level);
        Assert.Contains(id, line.RenderMessage());
        var logs = host.LogText();
        foreach (var personal in new[] { PolicyScenario.Requester, "Mila", AccessTestHost.Reason }) {
            Assert.DoesNotContain(personal, logs);
        }
    }

    [TestMethod]
    public async Task TheBoardHearsAboutApprovalsOncePerHourApartFromNewRequests()
    {
        var clock = new FixedAccessClock(DateTimeOffset.UtcNow);
        await using var host = await PolicyScenario.StartAsync(
            PolicyScenario.Automatic with { MonthlyLimit = 9 }, builder => builder.Services.AddSingleton<TimeProvider>(clock));

        await ApproveAsync(host);
        await ApproveAsync(host);

        Assert.HasCount(2, MailTo(host, PolicyScenario.Requester));
        Assert.HasCount(1, MailTo(host, AccessTestHost.BoardTo));

        var pending = await PolicyScenario.StatusOfAsync(host, PolicyScenario.Json(PolicyScenario.At(4, 6, 10), TimeSpan.FromHours(6)));

        Assert.AreEqual("pending", pending);
        var board = MailTo(host, AccessTestHost.BoardTo);
        Assert.HasCount(2, board, "an approval mail does not silence the one about a request that needs a decision");
        Assert.StartsWith("Nieuwe toegangsaanvraag", board[1].Subject);

        clock.Now = clock.Now.AddHours(1);
        await ApproveAsync(host);

        Assert.HasCount(3, MailTo(host, AccessTestHost.BoardTo));
    }

    [TestMethod]
    public async Task AnApprovalLogsNoAddressesNamesOrGroups()
    {
        await using var host = await PolicyScenario.StartAsync();

        await ApproveAsync(host);

        var logs = host.LogText();
        foreach (var personal in new[] { PolicyScenario.Requester, "Mila", PolicyScenario.Group, AccessTestHost.BoardTo, AccessTestHost.Reason }) {
            Assert.DoesNotContain(personal, logs);
        }
    }

    /// <summary>Documents from before there was a policy have no such field, and none is added for a manager's decision.</summary>
    [TestMethod]
    public async Task ADecisionOfAManagerIsNotMarkedAutomatic()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved));
        Assert.IsFalse(host.Cloud.StoredFields(AccessRequests.Id)!["decision"]!["mapValue"]!["fields"]!.AsObject().ContainsKey("automatic"));

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests/" + AccessRequests.Id, TestTokens.Manager());

        var body = await ApiBody.DataAsync(response);
        Assert.IsFalse(body.GetProperty("decision").TryGetProperty("automatic", out _));
        Assert.IsFalse(body.GetProperty("history")[1].TryGetProperty("automatic", out _));
    }

    [TestMethod]
    public async Task TheAnswerIsCreatedEvenWhenTheMailsFail()
    {
        await using var host = await PolicyScenario.StartAsync();
        host.Gmail.RejectNext(2);

        var created = await ApproveAsync(host);

        Assert.AreEqual("approved", created.GetProperty("status").GetString());
        Assert.IsFalse(created.GetProperty("decision").GetProperty("notified").GetBoolean());
    }
}
