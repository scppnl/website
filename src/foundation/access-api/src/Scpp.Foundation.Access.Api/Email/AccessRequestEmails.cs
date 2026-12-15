using System.Text;
using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>
/// The messages, in Dutch and plain text. A name or a text from a person only ever lands in the body, or in the encoded subject,
/// so it cannot add a header; the addresses are checked when the message is built (<see cref="GmailRawMessage"/>).
/// </summary>
internal static class AccessRequestEmails
{
    private const string Foundation = "Stichting Clubhuis De Wildert";

    /// <summary>What the requester is told about the latest decision on the request, which must have one.</summary>
    internal static GmailMessage Decision(AccessRequestRecord request, AccessEmailSettings settings)
    {
        var decision = request.Decision ?? throw new ArgumentException("The request has no decision.", nameof(request));
        var result = decision.Outcome == AccessDecisionOutcome.Approved ? "goedgekeurd" : "afgewezen";
        var revised = request.History.LastOrDefault(entry => entry.Event is AccessHistoryEvent.Approved or AccessHistoryEvent.Rejected)?.Revised == true;
        return new()
        {
            From = settings.From, FromName = AccessEmailSettings.FromName, To = request.Requester.Email, ReplyTo = settings.ReplyTo,
            Subject = revised ? $"Besluit over je toegangsaanvraag gewijzigd: {result}" : $"Je toegangsaanvraag is {result}",
            Text = DecisionText(request, decision, result, revised),
        };
    }

    private static string DecisionText(AccessRequestRecord request, AccessRequestDecisionRecord decision, string result, bool revised)
    {
        var text = new StringBuilder();
        text.AppendLine(request.Requester.Name is { } name ? $"Hallo {FirstName(name)}," : "Hallo,").AppendLine();
        text.AppendLine(revised
            ? $"Het besluit over je toegangsaanvraag is gewijzigd: je aanvraag is nu {result}."
            : $"Je toegangsaanvraag is {result}.").AppendLine();
        text.AppendLine($"Sloten: {AccessLockNames.List(request.Locks)}");
        text.AppendLine($"Periode: {DutchDateTime.Period(request.Start, request.End)}");
        text.AppendLine($"Categorie: {AccessRequestCategoryNames.Label(request.Category)}");
        text.AppendLine($"Reden: {request.Reason}");
        if (decision.By.Name is { } decidedBy) {
            text.AppendLine($"Besloten door: {decidedBy}");
        }

        if (decision.Comment.Length > 0) {
            text.AppendLine().AppendLine("Toelichting:").AppendLine(decision.Comment);
        }

        text.AppendLine().AppendLine("Heb je vragen? Beantwoord deze e-mail, dan komt je bericht bij het bestuur terecht.");
        return text.AppendLine().AppendLine("Met vriendelijke groet,").Append($"Het bestuur van {Foundation}").ToString();
    }

    /// <summary>What the board is told about a new request. A reply goes to the requester, when their address is a usable one.</summary>
    internal static GmailMessage Submitted(AccessRequestRecord request, AccessEmailSettings settings)
    {
        var who = request.Requester.Name ?? request.Requester.Email;
        var text = new StringBuilder();
        text.AppendLine($"{who} ({request.Requester.Email}) vraagt toegang aan.").AppendLine();
        text.AppendLine($"Sloten: {AccessLockNames.List(request.Locks)}");
        text.AppendLine($"Periode: {DutchDateTime.Period(request.Start, request.End)}");
        text.AppendLine($"Categorie: {AccessRequestCategoryNames.Label(request.Category)}");
        text.AppendLine($"Reden: {request.Reason}").AppendLine();
        text.AppendLine($"Bekijk de aanvraag en keur hem goed of af op {settings.RequestUrl(request.Id).AbsoluteUri}");
        text.AppendLine().Append("Beantwoord deze e-mail om de aanvrager te bereiken.");

        return new()
        {
            From = settings.From, FromName = AccessEmailSettings.FromName, To = settings.BoardTo,
            ReplyTo = MailboxAddress.IsValid(request.Requester.Email) ? request.Requester.Email : null,
            Subject = $"Nieuwe toegangsaanvraag van {who}", Text = text.ToString(),
        };
    }

    private static string FirstName(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}
