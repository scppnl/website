using System.Text;
using Scpp.Foundation.Booking.Api.Configuration;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class RenterEmailMessageTests
{
    private static BookingRecord Booking(BookingStatus status) => new()
    {
        Id = ManagementApi.FirstId,
        Status = status,
        Renter = new("Anne de Vries", "", "anne@example.org", ""),
        Building = "klein",
        GroupType = "family",
        Date = new(2099, 6, 4),
        Dayparts = ["ochtend", "middag"],
        Guests = 10,
        Remarks = "",
        SubmittedAt = DateTimeOffset.Parse("2026-12-01T10:00:00Z"),
        History = [],
        ExpiresAt = DateTimeOffset.Parse("2100-01-01T00:00:00Z"),
    };

    private static RenterEmail Email(BookingStatus status, bool undo = false, string comment = "") =>
        new(Booking(status), undo ? BookingHistoryEvent.Undone : BookingHistoryEvent.StatusChanged, comment);

    [TestMethod]
    [DataRow(BookingStatus.Approved, "Uw reservering van 04-06-2099 is goedgekeurd", "De overeenkomst volgt")]
    [DataRow(BookingStatus.Rejected, "Uw reservering van 04-06-2099 is afgewezen", "kunnen wij uw reservering niet goedkeuren")]
    [DataRow(BookingStatus.Cancelled, "Uw reservering van 04-06-2099 is geannuleerd", "Uw reservering is geannuleerd")]
    [DataRow(BookingStatus.Completed, "Uw reservering van 04-06-2099 is afgerond", "Bedankt voor uw reservering")]
    public void EachStatusHasItsOwnSubjectAndText(BookingStatus status, string subject, string sentence)
    {
        var email = Email(status);

        Assert.AreEqual(subject, RenterEmailMessage.Subject(email, "04-06-2099"));
        var text = RenterEmailMessage.Text(email, "04-06-2099");
        StringAssert.Contains(text, sentence);
        StringAssert.StartsWith(text, "Beste Anne de Vries,");
        StringAssert.Contains(text, "Datum: 04-06-2099");
        StringAssert.Contains(text, "Dagdelen: ochtend, middag");
        StringAssert.Contains(text, "Gebouw: Klein gebouw");
        StringAssert.EndsWith(text, "Stichting Blokhut De Wildert");
    }

    [TestMethod]
    public void TheTextAddressesTheRenterAsUAndNeverAsJe()
    {
        foreach (var status in Enum.GetValues<BookingStatus>()) {
            var text = RenterEmailMessage.Text(Email(status, comment: "Tot dan"), "04-06-2099");
            Assert.IsFalse(text.Contains(" je ", StringComparison.OrdinalIgnoreCase) || text.Contains(" jouw ", StringComparison.OrdinalIgnoreCase), status.ToString());
        }
    }

    [TestMethod]
    public void AnUndoUsesTheTextOfTheStatusItReturnsToUnderASubjectThatSaysItWasChanged()
    {
        var email = Email(BookingStatus.Requested, undo: true);

        Assert.AreEqual("Uw reservering van 04-06-2099 is gewijzigd", RenterEmailMessage.Subject(email, "04-06-2099"));
        var text = RenterEmailMessage.Text(email, "04-06-2099");
        StringAssert.Contains(text, "eerdere wijziging van uw reservering teruggedraaid");
        StringAssert.Contains(text, "weer in behandeling");
    }

    [TestMethod]
    public void TheCommentIsAddedAsAToelichtingAndLeftOutWhenThereIsNone()
    {
        Assert.Contains("Toelichting:\nU kunt de sleutel ophalen.", RenterEmailMessage.Text(Email(BookingStatus.Approved, comment: "U kunt de sleutel ophalen."), "04-06-2099"));
        Assert.DoesNotContain("Toelichting", RenterEmailMessage.Text(Email(BookingStatus.Approved), "04-06-2099"));
    }

    [TestMethod]
    public void TheMailGoesToTheRenterFromTheNoReplyAddressUnderTheSenderNameAndRepliesGoToTheRentalTeam()
    {
        var settings = new BookingEmailSettings("noreply@scpp.nl", "verhuur@scpp.nl", new(ManagementHost.ManageUrl),
            new() { ClientId = "c", ClientSecret = "s", RefreshToken = "r" });

        var raw = RenterEmailMessage.Create(Email(BookingStatus.Approved), settings, DateTimeOffset.UtcNow);

        var encoded = raw.Replace('-', '+').Replace('_', '/');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '=')));
        StringAssert.Contains(mime, "From: \"Blokhut De Wildert\" <noreply@scpp.nl>");
        StringAssert.Contains(mime, "To: anne@example.org");
        StringAssert.Contains(mime, "Reply-To: verhuur@scpp.nl");
    }

    [TestMethod]
    public void ARenterAddressThatIsNotAMailboxIsNeverPutInAHeader()
    {
        var settings = new BookingEmailSettings("noreply@scpp.nl", "verhuur@scpp.nl", new(ManagementHost.ManageUrl),
            new() { ClientId = "c", ClientSecret = "s", RefreshToken = "r" });
        var email = new RenterEmail(Booking(BookingStatus.Approved) with { Renter = new("A", "", "a@example.org\r\nBcc: x@example.org", "") }, BookingHistoryEvent.StatusChanged, "");

        Assert.ThrowsExactly<ArgumentException>(() => RenterEmailMessage.Create(email, settings, DateTimeOffset.UtcNow));
    }
}
