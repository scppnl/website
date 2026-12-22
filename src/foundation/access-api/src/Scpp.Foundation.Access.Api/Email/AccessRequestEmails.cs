using System.Text;
using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>A name or a text from a person only ever lands in the body, or in the encoded subject, so it cannot add a header; the addresses are checked when the message is built (<see cref="GmailRawMessage"/>).</summary>
internal static class AccessRequestEmails
{
    private const string Foundation = "Stichting Clubhuis De Wildert";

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
        if (decision.Automatic) {
            text.AppendLine("Automatisch goedgekeurd volgens het toegangsbeleid.");
        } else if (decision.By.Name is { } decidedBy) {
            text.AppendLine($"Besloten door: {decidedBy}");
        }

        if (decision.Comment.Length > 0) {
            text.AppendLine().AppendLine("Toelichting:").AppendLine(decision.Comment);
        }

        text.AppendLine().AppendLine("Heb je vragen? Beantwoord deze e-mail, dan komt je bericht bij het bestuur terecht.");
        return text.AppendLine().AppendLine("Met vriendelijke groet,").Append($"Het bestuur van {Foundation}").ToString();
    }

    internal static GmailMessage Submitted(AccessRequestRecord request, AccessEmailSettings settings) =>
        ToBoard(request, settings, $"Nieuwe toegangsaanvraag van {Who(request)}",
            $"{Who(request)} ({request.Requester.Email}) vraagt toegang aan.",
            $"Bekijk de aanvraag en keur hem goed of af op {settings.RequestUrl(request.Id).AbsoluteUri}");

    internal static GmailMessage ApprovedAutomatically(AccessRequestRecord request, AccessEmailSettings settings) =>
        ToBoard(request, settings, $"Toegangsaanvraag van {Who(request)} automatisch goedgekeurd",
            $"De aanvraag van {Who(request)} ({request.Requester.Email}) is automatisch goedgekeurd volgens het toegangsbeleid. " +
            "Je hoeft niets te doen.",
            $"Bekijk de aanvraag op {settings.RequestUrl(request.Id).AbsoluteUri}");

    internal static GmailMessage LockAccessFailed(AccessRequestRecord request, AccessEmailSettings settings) =>
        ToBoard(request, settings, $"Actie nodig: sloten niet ingesteld voor {Who(request)}",
            $"De aanvraag van {Who(request)} ({request.Requester.Email}) is automatisch goedgekeurd volgens het toegangsbeleid, " +
            "maar de toegang in Bold is nog niet ingesteld. De aanvrager heeft nog geen bericht gekregen.",
            $"Probeer de sloten opnieuw in te stellen op {settings.RequestUrl(request.Id).AbsoluteUri}{Environment.NewLine}" +
            "Dat mailt niemand: laat het de aanvrager daarna zelf weten, of keur de aanvraag opnieuw goed met e-mail.");

    private static GmailMessage ToBoard(
        AccessRequestRecord request, AccessEmailSettings settings, string subject, string introduction, string action)
    {
        var text = new StringBuilder();
        text.AppendLine(introduction).AppendLine();
        text.AppendLine($"Sloten: {AccessLockNames.List(request.Locks)}");
        text.AppendLine($"Periode: {DutchDateTime.Period(request.Start, request.End)}");
        text.AppendLine($"Categorie: {AccessRequestCategoryNames.Label(request.Category)}");
        text.AppendLine($"Reden: {request.Reason}").AppendLine();
        text.AppendLine(action);
        text.AppendLine().Append("Beantwoord deze e-mail om de aanvrager te bereiken.");

        return new()
        {
            From = settings.From, FromName = AccessEmailSettings.FromName, To = settings.BoardTo,
            ReplyTo = MailboxAddress.IsValid(request.Requester.Email) ? request.Requester.Email : null,
            Subject = subject, Text = text.ToString(),
        };
    }

    private static string Who(AccessRequestRecord request) => request.Requester.Name ?? request.Requester.Email;

    private static string FirstName(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}
