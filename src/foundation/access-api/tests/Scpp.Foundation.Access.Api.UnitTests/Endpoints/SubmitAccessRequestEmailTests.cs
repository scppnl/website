using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Access.Api.Email;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>The mail that goes with a new request: the board is told once it is stored.</summary>
[TestClass]
public sealed class SubmitAccessRequestEmailTests
{
    private static readonly DateTimeOffset Start = AccessRequests.Seconds(DateTimeOffset.UtcNow.AddDays(10));

    private static string Mila => TestTokens.Create(new TokenSpec { Email = "mila@scpp.nl", Name = "Mila Koster" });

    private static Task<HttpResponseMessage> SubmitAsync(AccessTestHost host, string token, string? json = null) =>
        host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", token, json ?? AccessTestHost.SubmitJson(Start, TimeSpan.FromHours(6)));

    [TestMethod]
    public async Task TheBoardIsToldAboutANewRequest()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await SubmitAsync(host, Mila);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var mail = host.Gmail.Mail.Single();
        Assert.AreEqual(AccessTestHost.FromHeader, mail.From);
        Assert.AreEqual(AccessTestHost.BoardTo, mail.To);
        Assert.AreEqual("mila@scpp.nl", mail.ReplyTo);
        Assert.AreEqual("Nieuwe toegangsaanvraag van Mila Koster", mail.Subject);
        StringAssert.Contains(mail.Body, "Mila Koster (mila@scpp.nl) vraagt toegang aan.");
        StringAssert.Contains(mail.Body, "Sloten: Voordeur grote gebouw, Magazijn buitendeur");
        StringAssert.Contains(mail.Body, $"Periode: {DutchDateTime.Period(Start, Start.AddHours(6))}");
        StringAssert.Contains(mail.Body, "Reden: " + AccessTestHost.Reason);
        StringAssert.Contains(mail.Body, AccessTestHost.ManageUrl + "/");
    }

    [TestMethod]
    public async Task TheMailIsSentOnlyAfterTheRequestIsStored()
    {
        await using var host = await AccessTestHost.StartAsync();
        var storedWhenSent = -1;
        host.Gmail.OnSend = () => storedWhenSent = host.Cloud.Writes;

        using var response = await SubmitAsync(host, Mila);

        Assert.AreEqual(1, storedWhenSent, "The request was written before Gmail was asked to send.");
    }

    [TestMethod]
    public async Task ARequesterWithoutANameIsIntroducedByTheirAddress()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await SubmitAsync(host, TestTokens.Create(new TokenSpec { Email = "mila@scpp.nl" }));

        Assert.AreEqual("Nieuwe toegangsaanvraag van mila@scpp.nl", host.Gmail.Mail.Single().Subject);
    }

    [TestMethod]
    public async Task ConcurrentSubmissionsAreAllStoredButMailTheBoardOncePerMember()
    {
        await using var host = await AccessTestHost.StartAsync(builder => builder.Services.AddSingleton<TimeProvider>(new FixedAccessClock(DateTimeOffset.UtcNow)));
        var alternateAddress = TestTokens.Create(new TokenSpec { Email = "mila-other@scpp.nl" });
        var otherMember = TestTokens.Create(new TokenSpec { Subject = "another-member", Email = "daan@scpp.nl" });

        var firstSubmission = SubmitAsync(host, Mila);
        var sameMemberSubmission = SubmitAsync(host, alternateAddress);
        using var first = await firstSubmission;
        using var sameMember = await sameMemberSubmission;
        using var other = await SubmitAsync(host, otherMember);

        Assert.AreEqual(HttpStatusCode.Created, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.Created, sameMember.StatusCode);
        Assert.AreEqual(HttpStatusCode.Created, other.StatusCode);
        Assert.AreEqual(3, host.Cloud.Writes);
        Assert.AreEqual(2, host.Gmail.Mail.Count);
        Assert.AreEqual(1, host.Gmail.Mail.Count(mail => mail.ReplyTo == "daan@scpp.nl"));
    }

    [TestMethod]
    public async Task ANewHourAllowsTheMemberToTriggerAnotherBoardNotification()
    {
        var clock = new FixedAccessClock(DateTimeOffset.UtcNow);
        await using var host = await AccessTestHost.StartAsync(builder => builder.Services.AddSingleton<TimeProvider>(clock));
        using var first = await SubmitAsync(host, Mila);

        clock.Now = clock.Now.AddHours(1);
        using var second = await SubmitAsync(host, Mila);

        Assert.AreEqual(HttpStatusCode.Created, second.StatusCode);
        Assert.AreEqual(2, host.Gmail.Mail.Count);
    }

    [TestMethod]
    public async Task WhenTheQuotaCannotBeCheckedTheRequestIsStillStored()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.BoardNotificationStatus = HttpStatusCode.InternalServerError;

        using var response = await SubmitAsync(host, Mila);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual(1, host.Cloud.Writes);
        Assert.IsEmpty(host.Gmail.Mail);
    }

    [TestMethod]
    public async Task AFailingMailDoesNotChangeTheAnswerOrTheStoredRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Gmail.RejectNext();

        using var response = await SubmitAsync(host, Mila);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var body = await ApiBody.DataAsync(response);
        Assert.IsNotNull(host.Cloud.Stored(body.GetProperty("id").GetString()!));
        Assert.IsEmpty(host.Gmail.Mail);
        StringAssert.Contains(host.LogText(), "\"submitted\" email unavailable (\"gmail-rejected\")");
    }

    [TestMethod]
    public async Task NothingIsMailedForARequestThatWasRefusedOrCouldNotBeStored()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var invalid = await SubmitAsync(host, Mila, """{"category":"kamp","locks":[],"start":"2030-01-01T10:00:00Z","end":"2030-01-01T12:00:00Z","reason":"kort"}""");
        host.Cloud.FirestoreFailure = new HttpRequestException("down");
        using var unavailable = await SubmitAsync(host, Mila);

        Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        Assert.IsEmpty(host.Gmail.Mail);
    }

    [TestMethod]
    public async Task TheLogHoldsNoAddressesNamesOrTextsOfTheMail()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await SubmitAsync(host, Mila);

        var log = host.LogText();
        foreach (var secret in new[] { "mila@scpp.nl", "Mila", "Koster", AccessTestHost.Reason, AccessTestHost.BoardTo, "test-secret", "test-refresh" }) {
            Assert.IsFalse(log.Contains(secret, StringComparison.Ordinal), $"The log holds '{secret}'.");
        }

        StringAssert.Contains(log, "\"submitted\" email accepted by Gmail (\"gmail-1\")");
    }
}
