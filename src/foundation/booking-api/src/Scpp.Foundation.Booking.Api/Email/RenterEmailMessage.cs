using System.Globalization;
using Scpp.Foundation.Booking.Api.Configuration;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api.Email;

/// <summary>
/// The mail to a renter about a change of status: plain Dutch text that addresses the renter as <i>u</i>, one text per status.
/// An undo uses the text of the status the reservation returns to, under a subject that says it was changed. It is sent from
/// <c>BookingEmail:From</c> under the name <i>Blokhut De Wildert</i>; a reply goes to the rental team (<c>BookingEmail:To</c>).
/// </summary>
internal static class RenterEmailMessage
{
    internal const string Signature = "Met vriendelijke groet,\nStichting Blokhut De Wildert";

    internal static string Create(RenterEmail email, BookingEmailSettings settings, DateTimeOffset now)
    {
        var booking = email.Booking;
        // Only validated mailbox addresses enter headers. Free text stays in the encoded body.
        if (!MailboxAddress.IsValid(booking.Renter.Email)) {
            throw new ArgumentException("Invalid renter mailbox.");
        }

        var date = booking.Date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
        return GmailRawMessage.Create(new()
        {
            From = settings.From, FromName = BookingEmailSettings.FromName, To = booking.Renter.Email, ReplyTo = settings.To, Subject = Subject(email, date), Text = Text(email, date),
        }, now);
    }

    internal static string Subject(RenterEmail email, string date) => email.IsUndo
        ? $"Uw reservering van {date} is gewijzigd"
        : $"Uw reservering van {date} is {Word(email.Booking.Status)}";

    internal static string Text(RenterEmail email, string date)
    {
        var booking = email.Booking;
        var lines = new List<string> { $"Beste {booking.Renter.Name},", "" };
        if (email.IsUndo) {
            lines.AddRange(["Wij hebben een eerdere wijziging van uw reservering teruggedraaid. Het vorige bericht over uw reservering is daarmee niet meer van toepassing.", ""]);
        }

        var introduction = booking.Status == BookingStatus.Completed && email.WebKeyUrl is not null
            ? "Uw reservering is afgerond. Wij hebben uw betaling en de ondertekende overeenkomst ontvangen. Bedankt voor uw reservering!"
            : Body(booking.Status);
        lines.AddRange([introduction, "", $"Datum: {date}", $"Dagdelen: {string.Join(", ", booking.Dayparts)}", $"Gebouw: {Building(booking.Building)}"]);
        if (booking.Status == BookingStatus.Completed && email.WebKeyUrl is { } url) {
            lines.AddRange(["", "Uw digitale sleutel", $"Met deze link opent u {Doors(booking.Building)} tijdens de huur:", "", url, "", "Geldig op de volgende tijden (Nederlandse tijd):"]);
            lines.AddRange(email.WebKeyPeriods.Select(period => $"{Local(period.Start, "dd-MM-yyyy HH.mm")}–{Local(period.End, "HH.mm")} uur"));
            lines.AddRange(["", "Bewaar de link zorgvuldig. Iedereen met deze link kan tijdens de reservering de genoemde deuren openen."]);
        }

        if (!string.IsNullOrWhiteSpace(email.Comment)) {
            lines.AddRange(["", "Toelichting:", email.Comment]);
        }

        lines.AddRange(["", "U kunt op dit bericht antwoorden als u vragen hebt.", "", Signature]);
        return string.Join('\n', lines);
    }

    private static string Word(BookingStatus status) => status switch
    {
        BookingStatus.Approved => "goedgekeurd",
        BookingStatus.Rejected => "afgewezen",
        BookingStatus.Cancelled => "geannuleerd",
        BookingStatus.Completed => "afgerond",
        _ => "in behandeling",
    };

    private static string Body(BookingStatus status) => status switch
    {
        BookingStatus.Approved => "Goed nieuws: uw reservering is goedgekeurd. De overeenkomst volgt in een apart bericht.",
        BookingStatus.Rejected => "Helaas kunnen wij uw reservering niet goedkeuren.",
        BookingStatus.Cancelled => "Uw reservering is geannuleerd.",
        BookingStatus.Completed => "Uw reservering is afgerond. Alles is geregeld en u hoeft niets meer te doen. Bedankt voor uw reservering.",
        _ => "Uw reservering is weer in behandeling. U hoort van ons zodra er meer bekend is.",
    };

    private static string Local(DateTimeOffset instant, string format) =>
        TimeZoneInfo.ConvertTime(instant, VenueTime.Zone).ToString(format, CultureInfo.InvariantCulture);

    private static string Doors(string building) => building switch
    {
        "groot" => "de voordeur van het grote gebouw",
        "klein" => "de voordeur van het kleine gebouw",
        "beide" => "de voordeuren van het grote en kleine gebouw",
        _ => "de gehuurde deuren",
    };

    private static string Building(string building) => building switch
    {
        "groot" => "Groot gebouw", "klein" => "Klein gebouw", "beide" => "Beide gebouwen", _ => "Alleen buitenterrein",
    };
}
