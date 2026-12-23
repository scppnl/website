using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

internal static class AccessRequestMapping
{
    internal static AccessRequestDto ToDto(this StoredAccessRequest stored) => stored.WithReservations(ReservationWarning.None);

    /// <summary>For the member who submitted: not who decided, why, or what happened before.</summary>
    internal static SubmittedAccessRequestDto ToSubmittedDto(this StoredAccessRequest stored) => new()
    {
        Id = stored.Request.Id,
        Requester = stored.Request.Requester.ToDto(),
        Locks = stored.Request.Locks,
        Start = stored.Request.Start,
        End = stored.Request.End,
        Reason = stored.Request.Reason,
        Category = stored.Request.Category,
        Status = stored.Request.Status,
        Decision = stored.Request.Decision is { } decision
            ? new() { Outcome = decision.Outcome, At = decision.At, Notified = decision.Notified, Automatic = decision.Automatic }
            : null,
        SubmittedAt = stored.Request.SubmittedAt,
        LockAccess = stored.Request.LockAccess?.ToDto(),
        Revision = stored.UpdateTime,
    };

    internal static AccessRequestDto WithReservations(this StoredAccessRequest stored, ReservationWarning warning) =>
        stored.Request.WithRevision(stored.UpdateTime, warning);

    private static AccessRequestDto WithRevision(this AccessRequestRecord record, string revision, ReservationWarning warning) => new()
    {
        Id = record.Id,
        Requester = record.Requester.ToDto(),
        Locks = record.Locks,
        Start = record.Start,
        End = record.End,
        Reason = record.Reason,
        Category = record.Category,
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
            Automatic = entry.Automatic,
        })],
        Revision = revision,
        ReservedPeriods = warning.Periods,
        ReservedPeriodsUnavailable = warning.Unavailable,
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
        Automatic = decision.Automatic,
    };

    private static AccessRequestPersonDto ToDto(this AccessRequestPerson person) => new() { Email = person.Email, Name = person.Name };
}
