using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

internal static class AccessRequestMapping
{
    /// <summary>The request with the version it was read or written at, which the manager sends back when changing it.</summary>
    internal static AccessRequestDto ToDto(this StoredAccessRequest stored) => stored.Request.WithRevision(stored.UpdateTime);

    private static AccessRequestDto WithRevision(this AccessRequestRecord record, string revision) => new()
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
        LockAccess = record.LockAccess?.ToDto(),
        History = [.. record.History.Select(entry => new AccessRequestHistoryEntryDto
        {
            Event = entry.Event,
            At = entry.At,
            Revised = entry.Revised,
            By = entry.By?.ToDto(),
            Notified = entry.Notified,
        })],
        Revision = revision,
    };

    private static AccessLockAccessDto ToDto(this AccessRequestLockAccessRecord access) => new()
    {
        Locks = [.. access.Locks.Select(share => new AccessLockShareDto { Lock = share.Lock, State = share.State })],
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
