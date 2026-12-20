using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

internal static class AccessRequests
{
    internal const string Id = "BBVjr4TU7Jtyj5c47tWd";

    internal static readonly AccessRequestPerson Karin = new("karin@scpp.nl", "Karin Willems");

    internal static AccessRequestRecord Pending(string id = Id, string requester = "mila@scpp.nl", DateTimeOffset? start = null, DateTimeOffset? submittedAt = null)
    {
        var from = start ?? Seconds(DateTimeOffset.UtcNow.AddDays(10));
        var submitted = submittedAt ?? Seconds(DateTimeOffset.UtcNow.AddDays(-1));
        return new()
        {
            Id = id,
            Requester = new(requester, "Mila Koster"),
            Locks = [AccessLockId.FrontDoorLargeBuilding, AccessLockId.WarehouseOuterDoor],
            Start = from,
            End = from.AddHours(6),
            Reason = "Winterkamp welpen: opbouw.",
            SubmittedAt = submitted,
            ExpiresAt = from.AddHours(6).AddMonths(3),
            History = [new() { Event = AccessHistoryEvent.Submitted, At = submitted }],
        };
    }

    internal static AccessRequestRecord Decided(AccessDecisionOutcome outcome, string comment = "Akkoord.", string id = Id, DateTimeOffset? start = null)
    {
        var pending = Pending(id, start: start);
        var at = pending.SubmittedAt.AddHours(1);
        return pending with
        {
            Status = outcome == AccessDecisionOutcome.Approved ? AccessRequestStatus.Approved : AccessRequestStatus.Rejected,
            Decision = new() { Outcome = outcome, By = Karin, At = at, Comment = comment, Notified = false },
            History =
            [
                .. pending.History,
                new()
                {
                    Event = outcome == AccessDecisionOutcome.Approved ? AccessHistoryEvent.Approved : AccessHistoryEvent.Rejected,
                    At = at,
                    By = Karin,
                    Notified = false,
                },
            ],
        };
    }

    internal static DateTimeOffset Seconds(DateTimeOffset instant) => DateTimeOffset.FromUnixTimeSeconds(instant.ToUnixTimeSeconds());
}
