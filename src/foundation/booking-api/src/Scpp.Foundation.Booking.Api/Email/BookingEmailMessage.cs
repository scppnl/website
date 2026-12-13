using System.Globalization;
using Scpp.Foundation.Booking.Api.Configuration;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api.Email;

internal static class BookingEmailMessage
{
    internal static string Create(BookingRequestDto request, string bookingId, BookingEmailSettings settings, DateTimeOffset now)
    {
        // Only validated mailbox addresses enter headers. Free text stays in the encoded body.
        if (!MailboxAddress.IsValid(request.Email)) {
            throw new ArgumentException("Invalid reply mailbox.");
        }

        var date = request.Date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
        var building = request.Building switch {
            "groot" => "Groot gebouw", "klein" => "Klein gebouw", "beide" => "Beide gebouwen", _ => "Alleen buitenterrein"
        };
        var group = request.GroupType switch {
            "family" => "Gezin of familie", "school" => "School", "business" => "Bedrijf", _ => "Anders"
        };
        var dayparts = string.Join(", ", new[] { "ochtend", "middag", "avond" }.Where(part => request.Dayparts!.Contains(part)));
        var text = $"""
            Nieuwe verhuuraanvraag

            Dit is een aanvraag. De reservering moet nog worden bevestigd.

            Naam: {request.Name}
            Organisatie: {Optional(request.Organisation)}
            E-mailadres: {request.Email}
            Telefoon: {Optional(request.Phone)}
            Gebouw: {building}
            Type groep: {group}
            Datum: {date}
            Dagdelen: {dayparts}
            Aantal gasten: {request.Guests.ToString(CultureInfo.InvariantCulture)}

            Opmerkingen:
            {Optional(request.Remarks)}

            Bekijk de aanvraag en keur hem goed of af op {settings.ReservationUrl(bookingId).AbsoluteUri}

            Beantwoord deze e-mail om de aanvrager te bereiken.
            """;
        return GmailRawMessage.Create(new()
        {
            From = settings.From, FromName = BookingEmailSettings.FromName, To = settings.To, ReplyTo = request.Email, Subject = $"Nieuwe verhuuraanvraag – {date}", Text = text,
        }, now);
    }

    private static string Optional(string? value) => string.IsNullOrWhiteSpace(value) ? "Niet opgegeven" : value;
}
