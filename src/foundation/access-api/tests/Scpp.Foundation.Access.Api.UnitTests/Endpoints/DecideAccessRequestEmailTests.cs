using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>The mail that goes with a decision: <c>notify</c> mails the requester once the decision is stored.</summary>
[TestClass]
public sealed class DecideAccessRequestEmailTests
{
    private const string Path = "/access/requests/" + AccessRequests.Id + "/decision";
    private const string Approve = """{"outcome":"approved","comment":"Akkoord.","notify":true}""";
    private const string Reject = """{"outcome":"rejected","comment":"Dan is het gebouw al bezet.","notify":true}""";

    private static Task<HttpResponseMessage> PutAsync(AccessTestHost host, string json, string? token = null) =>
        host.SendWithTokenAsync(HttpMethod.Put, Path, token ?? TestTokens.Karin(), json);

    [TestMethod]
    public async Task UndoAcceptsTheRevisionReturnedAfterMailDelivery()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var approved = await PutAsync(host, Approve);
        var decision = await ApiBody.DataAsync(approved);
        Assert.IsTrue(decision.GetProperty("decision").GetProperty("notified").GetBoolean());
        var revision = decision.GetProperty("revision").GetString()!;
        Assert.AreEqual(host.Cloud.Revision(AccessRequests.Id), revision);

        using var undo = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin(), ifMatch: AccessTestHost.Quoted(revision));
        Assert.AreEqual(HttpStatusCode.OK, undo.StatusCode);
        Assert.AreEqual(AccessRequestStatus.Pending, host.Cloud.Stored(AccessRequests.Id)!.Status);
    }

    [TestMethod]
    public async Task NotifyMailsTheRequesterTheDecisionAndRecordsIt()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await PutAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var mail = host.Gmail.Mail.Single();
        Assert.AreEqual(AccessTestHost.FromHeader, mail.From);
        Assert.AreEqual("mila@scpp.nl", mail.To);
        Assert.AreEqual(AccessTestHost.ReplyTo, mail.ReplyTo);
        Assert.AreEqual("Je toegangsaanvraag is goedgekeurd", mail.Subject);
        StringAssert.Contains(mail.Body, "Hallo Mila,");
        StringAssert.Contains(mail.Body, "Je toegangsaanvraag is goedgekeurd.");
        StringAssert.Contains(mail.Body, "Sloten: Voordeur grote gebouw, Magazijn buitendeur");
        StringAssert.Contains(mail.Body, "Reden: Winterkamp welpen: opbouw.");
        StringAssert.Contains(mail.Body, "Besloten door: Karin Willems");
        StringAssert.Contains(mail.Body, "Toelichting:\r\nAkkoord.");

        var body = await ApiBody.DataAsync(response);
        Assert.IsTrue(body.GetProperty("decision").GetProperty("notified").GetBoolean());
        Assert.IsTrue(body.GetProperty("history").EnumerateArray().Last().GetProperty("notified").GetBoolean());
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.IsTrue(stored.Decision!.Notified);
        Assert.IsTrue(stored.History.Last().Notified);
        Assert.AreEqual(AccessRequestStatus.Approved, stored.Status);
    }

    [TestMethod]
    public async Task ARejectionIsMailedAsARejectionWithItsExplanation()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await PutAsync(host, Reject);

        var mail = host.Gmail.Mail.Single();
        Assert.AreEqual("Je toegangsaanvraag is afgewezen", mail.Subject);
        StringAssert.Contains(mail.Body, "Toelichting:\r\nDan is het gebouw al bezet.");
        Assert.AreEqual(AccessRequestStatus.Rejected, host.Cloud.Stored(AccessRequests.Id)!.Status);
    }

    [TestMethod]
    public async Task WithoutAnExplanationTheMailHasNoExplanationSection()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await PutAsync(host, """{"outcome":"approved","notify":true}""");

        Assert.IsFalse(host.Gmail.Mail.Single().Body.Contains("Toelichting", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("""{"outcome":"approved","comment":"Akkoord.","notify":false}""")]
    [DataRow("""{"outcome":"approved","comment":"Akkoord."}""")]
    public async Task WithoutNotifyNobodyIsMailed(string json)
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await PutAsync(host, json);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsEmpty(host.Gmail.Mail);
        Assert.AreEqual(0, host.Gmail.TokenRequests, "Google is not even asked for a token.");
        var body = await ApiBody.DataAsync(response);
        Assert.IsFalse(body.GetProperty("decision").GetProperty("notified").GetBoolean());
        Assert.IsFalse(host.Cloud.Stored(AccessRequests.Id)!.Decision!.Notified);
    }

    [TestMethod]
    public async Task AFailingMailLeavesTheDecisionStandingAndUnnotified()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Gmail.RejectNext();

        using var response = await PutAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var body = await ApiBody.DataAsync(response);
        Assert.AreEqual("approved", body.GetProperty("status").GetString());
        Assert.IsFalse(body.GetProperty("decision").GetProperty("notified").GetBoolean());
        Assert.IsFalse(body.GetProperty("history").EnumerateArray().Last().GetProperty("notified").GetBoolean());
        Assert.IsEmpty(host.Gmail.Mail);
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.AreEqual(AccessRequestStatus.Approved, stored.Status);
        Assert.IsFalse(stored.Decision!.Notified);
        StringAssert.Contains(host.LogText(), "\"decision\" email unavailable (\"gmail-rejected\")");
    }

    [TestMethod]
    public async Task RepeatingTheDecisionAfterAFailedMailTriesTheMailAgain()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Gmail.RejectNext();
        using var first = await PutAsync(host, Approve);
        var writes = host.Cloud.Writes;

        using var second = await PutAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.OK, second.StatusCode);
        Assert.AreEqual(1, host.Gmail.Mail.Count);
        var body = await ApiBody.DataAsync(second);
        Assert.IsTrue(body.GetProperty("decision").GetProperty("notified").GetBoolean());
        Assert.IsTrue(host.Cloud.Stored(AccessRequests.Id)!.Decision!.Notified);
        Assert.AreEqual(writes + 2, host.Cloud.Writes, "Only the notification claim and delivery are written.");
        Assert.AreEqual(2, host.Cloud.Stored(AccessRequests.Id)!.History.Count, "Retrying adds no history entry.");
    }

    [TestMethod]
    public async Task RepeatingTheDecisionAfterAMailWasSentDoesNotMailAgain()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        using var first = await PutAsync(host, Approve);

        using var second = await PutAsync(host, Approve);
        using var byAnotherManager = await PutAsync(host, Approve, TestTokens.ManagerNamed("jan@scpp.nl", "Jan de Vries"));

        Assert.AreEqual(1, host.Gmail.Mail.Count);
        var body = await ApiBody.DataAsync(byAnotherManager);
        Assert.IsTrue(body.GetProperty("decision").GetProperty("notified").GetBoolean(), "The answer still says the requester was mailed.");
    }

    [TestMethod]
    public async Task OverlappingIdenticalDecisionsSendOnlyOneMail()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Gmail.BeforeSendAsync = cancellationToken => {
            entered.TrySetResult();
            return release.Task.WaitAsync(cancellationToken);
        };

        var sending = PutAsync(host, Approve);
        try {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            using var overlapping = await PutAsync(host, Approve).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.AreEqual(HttpStatusCode.OK, overlapping.StatusCode);
            Assert.IsEmpty(host.Gmail.Mail);
        } finally {
            release.TrySetResult();
        }

        using var first = await sending;
        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
        Assert.AreEqual(1, host.Gmail.Mail.Count);
        Assert.IsTrue(host.Cloud.Stored(AccessRequests.Id)!.Decision!.Notified);
    }

    [TestMethod]
    public async Task ADeliveryGmailDidNotConfirmIsNotRetried()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Gmail.SendAnswers.Enqueue(HttpStatusCode.InternalServerError);

        using var first = await PutAsync(host, Approve);
        using var repeated = await PutAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, repeated.StatusCode);
        Assert.IsEmpty(host.Gmail.Mail);
        Assert.IsFalse(host.Cloud.Stored(AccessRequests.Id)!.Decision!.Notified);
    }

    [TestMethod]
    public async Task ARevisionIsMailedAsAChangedDecision()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        using var first = await PutAsync(host, Approve);

        using var revised = await PutAsync(host, Reject);

        var mails = host.Gmail.Mail;
        Assert.AreEqual(2, mails.Count);
        Assert.AreEqual("Besluit over je toegangsaanvraag gewijzigd: afgewezen", mails[1].Subject);
        StringAssert.Contains(mails[1].Body, "Het besluit over je toegangsaanvraag is gewijzigd: je aanvraag is nu afgewezen.");
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.IsTrue(stored.Decision!.Notified);
        Assert.IsTrue(stored.History.Last().Revised);
        Assert.IsTrue(stored.History.Last().Notified);
        Assert.IsTrue(stored.History[1].Notified, "The earlier entry keeps what it was.");
    }

    [TestMethod]
    public async Task ARevisionWithoutNotifyIsNotMarkedAsNotified()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        using var first = await PutAsync(host, Approve);

        using var revised = await PutAsync(host, """{"outcome":"rejected","comment":"Toch niet."}""");

        Assert.AreEqual(1, host.Gmail.Mail.Count);
        var body = await ApiBody.DataAsync(revised);
        Assert.IsFalse(body.GetProperty("decision").GetProperty("notified").GetBoolean(), "The mail that went out told them the earlier decision.");
    }

    [TestMethod]
    public async Task NothingIsMailedForARequestThatIsMissingOrTheManagersOwn()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending("OTHERidOTHERidOTHERi", requester: "karin@scpp.nl"));

        using var missing = await PutAsync(host, Approve);
        using var own = await host.SendWithTokenAsync(HttpMethod.Put, "/access/requests/OTHERidOTHERidOTHERi/decision", TestTokens.Karin(), Approve);

        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.AreEqual(HttpStatusCode.Forbidden, own.StatusCode);
        Assert.IsEmpty(host.Gmail.Mail);
    }

    [TestMethod]
    public async Task NothingIsMailedWhenOthersKeepChangingTheRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Cloud.ChangeBehindTheApi(3);

        using var response = await PutAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.IsEmpty(host.Gmail.Mail, "A decision that was not stored is not told to anyone.");
    }

    [TestMethod]
    public async Task NothingIsMailedWhenTheDecisionCouldNotBeStored()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Cloud.FailNextUpdate(HttpStatusCode.InternalServerError);

        using var response = await PutAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.IsEmpty(host.Gmail.Mail);
    }

    [TestMethod]
    public async Task WithdrawingADecisionNeverMails()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Decided(AccessDecisionOutcome.Approved));

        using var response = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsEmpty(host.Gmail.Mail);
    }

    [TestMethod]
    public async Task ARequesterWhoCannotBeWrittenToIsNotAnError()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(requester: "not an address"));
        host.Bold.AddUser("not an address", 5002);

        using var response = await PutAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsEmpty(host.Gmail.Mail);
        var body = await ApiBody.DataAsync(response);
        Assert.IsFalse(body.GetProperty("decision").GetProperty("notified").GetBoolean());
        StringAssert.Contains(host.LogText(), "\"decision\" email unavailable (\"invalid-recipient\")");
    }

    [TestMethod]
    public async Task ARecordThatConflictsOnceIsWrittenOnTheNextAttempt()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Cloud.AfterUpdates(3); // the decision, the lock access, the mail claim; then the record changes behind the API
        host.Cloud.ChangeBehindTheApi(1);

        using var response = await PutAsync(host, Approve);

        Assert.AreEqual(1, host.Gmail.Mail.Count);
        Assert.IsTrue(host.Cloud.Stored(AccessRequests.Id)!.Decision!.Notified);
    }

    [TestMethod]
    public async Task ARecordThatKeepsConflictingDoesNotAllowAnotherSend()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Cloud.AfterUpdates(3); // the decision, the lock access, the mail claim; then the record changes behind the API
        host.Cloud.ChangeBehindTheApi(3);

        using var response = await PutAsync(host, Approve);
        using var repeated = await PutAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, repeated.StatusCode);
        Assert.AreEqual(1, host.Gmail.Mail.Count);
        Assert.IsFalse(host.Cloud.Stored(AccessRequests.Id)!.Decision!.Notified);
        StringAssert.Contains(host.LogText(), "e-mail result could not be recorded");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task MailForAnEarlierRevisionIsRecordedWithoutChangingTheNewDecision(bool withdrawFirst)
    {
        await using var host = await AccessTestHost.StartAsync(builder => builder.Services.AddSingleton<TimeProvider>(new FixedAccessClock(DateTimeOffset.UtcNow)));
        host.Cloud.Seed(AccessRequests.Pending());
        host.Gmail.BeforeSendAsync = async _ => {
            if (withdrawFirst) {
                using var withdrawn = await host.SendWithTokenAsync(HttpMethod.Delete, Path, TestTokens.Karin());
                Assert.AreEqual(HttpStatusCode.OK, withdrawn.StatusCode);
            }

            var next = withdrawFirst
                ? """{"outcome":"approved","comment":"Akkoord."}"""
                : """{"outcome":"rejected","comment":"Toch niet."}""";
            using var revised = await PutAsync(host, next);
            Assert.AreEqual(HttpStatusCode.OK, revised.StatusCode);
        };

        using var response = await PutAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual(1, host.Gmail.Mail.Count);
        var stored = host.Cloud.Stored(AccessRequests.Id)!;
        Assert.AreEqual(withdrawFirst ? AccessRequestStatus.Approved : AccessRequestStatus.Rejected, stored.Status);
        Assert.IsTrue(stored.History[1].Notified);
        Assert.IsFalse(stored.History.Last().Notified);
        Assert.IsFalse(stored.Decision!.Notified);
    }

    [TestMethod]
    public async Task ARequestRemovedDuringDeliveryDoesNotReturnAStaleDecision()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Cloud.AfterUpdates(3); // the decision, the lock access, the mail claim; then the record changes behind the API
        host.Cloud.DeleteBehindTheApi();

        using var response = await PutAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual(1, host.Gmail.Mail.Count);
        Assert.IsNull(host.Cloud.Stored(AccessRequests.Id));
    }

    [TestMethod]
    public async Task TheLogHoldsNoAddressesNamesOrTextsOfTheMail()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());
        host.Gmail.RejectNext();
        using var failed = await PutAsync(host, Approve);
        using var sent = await PutAsync(host, Approve);

        var log = host.LogText();
        foreach (var secret in new[] { "mila@scpp.nl", "Mila", "Koster", "karin@scpp.nl", "Karin", "Winterkamp", "Akkoord", AccessTestHost.ReplyTo, "test-secret", "test-refresh", "private provider body" }) {
            Assert.IsFalse(log.Contains(secret, StringComparison.Ordinal), $"The log holds '{secret}'.");
        }

        StringAssert.Contains(log, "\"decision\" email accepted by Gmail (\"gmail-1\")");
    }
}
