using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

internal static class AccessRequestMapping
{
    /// <summary>The request with the version it was read or written at, which the manager sends back when changing it.</summary>
    internal static AccessRequestDto ToDto(this StoredAccessRequest stored) => stored.WithReservations(ReservationWarning.None);

    /// <summary>The request with the warning about the reservations that overlap it: the periods, or that they could not be read.</summary>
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
    };

    private static AccessRequestPersonDto ToDto(this AccessRequestPerson person) => new() { Email = person.Email, Name = person.Name };
}
