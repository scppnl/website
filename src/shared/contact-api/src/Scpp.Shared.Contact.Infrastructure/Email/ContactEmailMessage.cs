using Scpp.Shared.Contact.Domain.Models;
using Scpp.Shared.Gmail;

namespace Scpp.Shared.Contact.Infrastructure.Email;

internal static class ContactEmailMessage
{
    internal static string Create(ContactSubmission request, ContactEmailSettings settings, DateTimeOffset now)
    {
        var to = settings.Recipient(request.Source);
        var from = settings.Sender(request.Source);
        if (!MailboxAddress.IsValid(request.Email) || !MailboxAddress.IsValid(from) || !MailboxAddress.IsValid(to)) {
            throw new ArgumentException("Invalid contact mailbox.");
        }

        var source = request.Source == "foundation" ? "Stichting Clubhuis De Wildert" : "Scouting Petrus & Paulus";
        var subject = request.Subject switch
        {
            "question" => "Algemene vraag", "viewing" => "Bezichtiging", "other" => "Anders", _ => "Niet opgegeven"
        };
        var extra = request.Source == "foundation"
            ? $"Telefoon: {Optional(request.Phone)}\nOnderwerp: {subject}"
            : $"Naam kind: {Optional(request.ChildName)}";
        var text = $"""
            Nieuw contactbericht voor {source}

            Naam: {request.Name}
            E-mailadres: {request.Email}
            {extra}

            Bericht:
            {request.Message}
            """;
        var title = request.Source == "foundation" ? $"Contact stichting – {subject}" : "Contact vereniging";
        return GmailRawMessage.Create(new()
        {
            From = from, To = to, ReplyTo = request.Email, Subject = title, Text = text,
        }, now);
    }

    private static string Optional(string? value) => string.IsNullOrWhiteSpace(value) ? "Niet opgegeven" : value;
}
