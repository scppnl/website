using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.Email;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Access.Api.UnitTests.Email;

/// <summary>The wording of the messages, which people read and so pin down exactly.</summary>
[TestClass]
public sealed class AccessRequestEmailsTests
{
    private static readonly AccessEmailSettings Settings = new(AccessTestHost.From, AccessTestHost.ReplyTo, AccessTestHost.BoardTo,
        new(AccessTestHost.ManageUrl), new() { ClientId = "id", ClientSecret = "secret", RefreshToken = "refresh" });

    /// <summary>Monday 28 December 2026, 17:00 to 23:00 in Amsterdam.</summary>
    private static readonly DateTimeOffset Start = new(2026, 12, 28, 16, 0, 0, TimeSpan.Zero);

    private static AccessRequestRecord Decided(AccessDecisionOutcome outcome, string comment = "Akkoord.", bool revised = false)
    {
        var decided = AccessRequests.Decided(outcome, comment, start: Start) with { Category = AccessRequestCategory.Camp };
        return revised ? decided with { History = [.. decided.History.Take(1), new() { Event = decided.History[1].Event, At = decided.History[1].At, By = decided.History[1].By, Revised = true }] } : decided;
    }

    [TestMethod]
    public void AnApprovalIsTheDecisionWithItsExplanationAndWhoMadeIt()
    {
        var message = AccessRequestEmails.Decision(Decided(AccessDecisionOutcome.Approved, "Akkoord. Wil je na afloop de verwarming terugzetten?"), Settings);

        Assert.AreEqual(AccessTestHost.From, message.From);
        Assert.AreEqual("Blokhut De Wildert", message.FromName);
        Assert.AreEqual("mila@scpp.nl", message.To);
        Assert.AreEqual(AccessTestHost.ReplyTo, message.ReplyTo);
        Assert.AreEqual("Je toegangsaanvraag is goedgekeurd", message.Subject);
        Assert.AreEqual("""
            Hallo Mila,

            Je toegangsaanvraag is goedgekeurd.

            Sloten: Voordeur grote gebouw, Magazijn buitendeur
            Periode: maandag 28 december 2026 van 17:00 tot 23:00
            Categorie: Kamp
            Reden: Winterkamp welpen: opbouw.
            Besloten door: Karin Willems

            Toelichting:
            Akkoord. Wil je na afloop de verwarming terugzetten?

            Heb je vragen? Beantwoord deze e-mail, dan komt je bericht bij het bestuur terecht.

            Met vriendelijke groet,
            Het bestuur van Stichting Clubhuis De Wildert
            """.ReplaceLineEndings(), message.Text.ReplaceLineEndings());
    }

    [TestMethod]
    public void ARejectionWithoutAnExplanationHasNoExplanationSection()
    {
        var message = AccessRequestEmails.Decision(Decided(AccessDecisionOutcome.Rejected, ""), Settings);

        Assert.AreEqual("Je toegangsaanvraag is afgewezen", message.Subject);
        StringAssert.Contains(message.Text, "Je toegangsaanvraag is afgewezen.");
        Assert.IsFalse(message.Text.Contains("Toelichting", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ARevisionSaysThatTheDecisionChanged()
    {
        var message = AccessRequestEmails.Decision(Decided(AccessDecisionOutcome.Rejected, "Toch niet.", revised: true), Settings);

        Assert.AreEqual("Besluit over je toegangsaanvraag gewijzigd: afgewezen", message.Subject);
        StringAssert.Contains(message.Text, "Het besluit over je toegangsaanvraag is gewijzigd: je aanvraag is nu afgewezen.");
        Assert.IsFalse(message.Text.Contains("Je toegangsaanvraag is afgewezen.", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ARequesterWithoutANameIsGreetedWithoutOne()
    {
        var request = Decided(AccessDecisionOutcome.Approved) with { Requester = new("mila@scpp.nl", null) };

        StringAssert.StartsWith(AccessRequestEmails.Decision(request, Settings).Text, "Hallo,");
    }

    [TestMethod]
    public void AManagerWithoutANameIsNotNamedAndTheirAddressIsNotShown()
    {
        var decided = Decided(AccessDecisionOutcome.Approved);
        var request = decided with { Decision = decided.Decision! with { By = new("karin@scpp.nl", null) } };

        var text = AccessRequestEmails.Decision(request, Settings).Text;

        Assert.IsFalse(text.Contains("Besloten door", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("karin@scpp.nl", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ADecisionIsGreetedWithTheFirstNameOnly()
    {
        var request = Decided(AccessDecisionOutcome.Approved) with { Requester = new("mila@scpp.nl", "  Mila  van der Koster") };

        StringAssert.StartsWith(AccessRequestEmails.Decision(request, Settings).Text, "Hallo Mila,");
    }

    [TestMethod]
    public void ARequestWithoutADecisionHasNothingToTell() =>
        Assert.Throws<ArgumentException>(() => AccessRequestEmails.Decision(AccessRequests.Pending(start: Start), Settings));

    [TestMethod]
    public void TheBoardIsToldWhoAsksForWhatAndWhereToDecide()
    {
        var message = AccessRequestEmails.Submitted(AccessRequests.Pending(start: Start) with { Category = AccessRequestCategory.Camp }, Settings);

        Assert.AreEqual(AccessTestHost.From, message.From);
        Assert.AreEqual("Blokhut De Wildert", message.FromName);
        Assert.AreEqual(AccessTestHost.BoardTo, message.To);
        Assert.AreEqual("mila@scpp.nl", message.ReplyTo);
        Assert.AreEqual("Nieuwe toegangsaanvraag van Mila Koster", message.Subject);
        Assert.AreEqual("""
            Mila Koster (mila@scpp.nl) vraagt toegang aan.

            Sloten: Voordeur grote gebouw, Magazijn buitendeur
            Periode: maandag 28 december 2026 van 17:00 tot 23:00
            Categorie: Kamp
            Reden: Winterkamp welpen: opbouw.

            Bekijk de aanvraag en keur hem goed of af op https://blokhutdewildert.nl/beheer/toegangsaanvragen/BBVjr4TU7Jtyj5c47tWd

            Beantwoord deze e-mail om de aanvrager te bereiken.
            """.ReplaceLineEndings(), message.Text.ReplaceLineEndings());
    }

    [TestMethod]
    [DataRow("https://blokhutdewildert.nl/beheer/toegangsaanvragen")]
    [DataRow("https://blokhutdewildert.nl/beheer/toegangsaanvragen/")]
    [DataRow("https://blokhutdewildert.nl/beheer/toegangsaanvragen?x=1")]
    public void TheLinkNamesTheRequestWhateverTheEndOfTheConfiguredAddressIs(string manageUrl)
    {
        var settings = new AccessEmailSettings(AccessTestHost.From, AccessTestHost.ReplyTo, AccessTestHost.BoardTo, new(manageUrl),
            new() { ClientId = "id", ClientSecret = "secret", RefreshToken = "refresh" });

        var message = AccessRequestEmails.Submitted(AccessRequests.Pending(start: Start), settings);

        StringAssert.Contains(message.Text, "op https://blokhutdewildert.nl/beheer/toegangsaanvragen/BBVjr4TU7Jtyj5c47tWd");
        Assert.IsFalse(message.Text.Contains("x=1", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ARequesterWithoutANameIsIntroducedByTheirAddress()
    {
        var request = AccessRequests.Pending(start: Start) with { Requester = new("mila@scpp.nl", null) };

        var message = AccessRequestEmails.Submitted(request, Settings);

        Assert.AreEqual("Nieuwe toegangsaanvraag van mila@scpp.nl", message.Subject);
        StringAssert.StartsWith(message.Text, "mila@scpp.nl (mila@scpp.nl) vraagt toegang aan.");
    }

    [TestMethod]
    public void ARequesterWhoCannotBeWrittenToGetsNoReplyAddress()
    {
        var request = AccessRequests.Pending(start: Start) with { Requester = new("not an address", "Mila") };

        Assert.IsNull(AccessRequestEmails.Submitted(request, Settings).ReplyTo);
    }

    [TestMethod]
    public void ANameWithALineBreakCannotAddAHeader()
    {
        var request = AccessRequests.Pending(start: Start) with { Requester = new("mila@scpp.nl", "Mila\r\nBcc: victim@example.org") };

        var mail = SentMail.Parse(GmailRawMessage.Create(AccessRequestEmails.Submitted(request, Settings), Start));

        Assert.IsFalse(mail.Headers.Contains("Bcc:", StringComparison.Ordinal));
        Assert.AreEqual("Nieuwe toegangsaanvraag van Mila\r\nBcc: victim@example.org", mail.Subject);
        StringAssert.Contains(mail.Body, "Mila\r\nBcc: victim@example.org (mila@scpp.nl)");
    }

    [TestMethod]
    public void ALongNameStillMakesAWellFormedSubject()
    {
        var request = AccessRequests.Pending(start: Start) with { Requester = new("mila@scpp.nl", string.Concat(Enumerable.Repeat("Zoë Koster-Ünal ", 10))) };

        var mail = SentMail.Parse(GmailRawMessage.Create(AccessRequestEmails.Submitted(request, Settings), Start));

        Assert.AreEqual("Nieuwe toegangsaanvraag van " + request.Requester.Name, mail.Subject);
    }
}
