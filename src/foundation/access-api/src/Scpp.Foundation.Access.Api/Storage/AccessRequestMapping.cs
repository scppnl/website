using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

internal static class AccessRequestMapping
{
    internal static AccessRequestDto ToDto(this AccessRequestRecord record) => new()
    {
        Id = record.Id,
        Requester = record.Requester.ToDto(),
        Locks = record.Locks,
        Start = record.Start,
        End = record.End,
        Reason = record.Reason,
        Status = record.Status,
        Decision = record.Decision?.ToDto(),
        SubmittedAt = record.SubmittedAt,
        History = [.. record.History.Select(entry => new AccessRequestHistoryEntryDto
        {
            Event = entry.Event,
            At = entry.At,
            Revised = entry.Revised,
            By = entry.By?.ToDto(),
            Notified = entry.Notified,
        })],
    };

    private static AccessDecisionRecordDto ToDto(this AccessRequestDecisionRecord decision) => new()
    {
        Outcome = decision.Outcome,
        By = decision.By.ToDto(),
        At = decision.At,
        Comment = decision.Comment,
        Notified = decision.Notified,
    };

    private static AccessRequestPersonDto ToDto(this AccessRequestPerson person) => new() { Email = person.Email, Name = person.Name };
}
