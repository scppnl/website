using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Decisions;

/// <summary>Pure, so the rules are the same wherever they are applied.</summary>
internal static class AccessRequestDecisions
{
    internal const int MaxCommentLength = 1000;

    /// <summary>A decision that is already in place (same outcome and comment) changes nothing, so the same <c>PUT</c> can be repeated. Nobody is e-mailed yet, so <c>notified</c> is false whatever was asked.</summary>
    internal static AccessRequestChange Decide(
        AccessRequestRecord request, AccessDecisionOutcome outcome, string comment, AccessRequestPerson by, DateTimeOffset now)
    {
        var trimmed = comment.Trim();
        if (request.Decision is { } current && current.Outcome == outcome && current.Comment == trimmed) {
            return new() { Request = request, Changed = false };
        }

        var at = Seconds(now);
        var decided = request with
        {
            Status = outcome == AccessDecisionOutcome.Approved ? AccessRequestStatus.Approved : AccessRequestStatus.Rejected,
            Decision = new AccessRequestDecisionRecord { Outcome = outcome, By = by, At = at, Comment = trimmed, Notified = false },
            History =
            [
                .. request.History,
                new AccessRequestHistoryRecord
                {
                    Event = outcome == AccessDecisionOutcome.Approved ? AccessHistoryEvent.Approved : AccessHistoryEvent.Rejected,
                    At = at,
                    Revised = request.Decision is not null,
                    By = by,
                    Notified = false,
                },
            ],
        };
        return new() { Request = decided, Changed = true };
    }

    /// <summary>The approval of a new request by the access policy, recorded like a manager's, with <paramref name="by"/> as its actor.</summary>
    internal static AccessRequestRecord ApproveAutomatically(AccessRequestRecord request, AccessRequestPerson by, DateTimeOffset now)
    {
        var approved = Decide(request, AccessDecisionOutcome.Approved, "", by, now).Request;
        return approved with
        {
            Decision = approved.Decision! with { Automatic = true },
            History = [.. approved.History.SkipLast(1), approved.History[^1] with { Automatic = true }],
        };
    }

    internal static AccessRequestRecord SetNotification(
        AccessRequestRecord request, int revision, AccessRequestHistoryRecord entry)
    {
        var history = request.History.ToArray();
        history[revision] = entry;
        var decision = request.Decision;
        if (decision is not null && revision == history.Length - 1 && entry.Notified is { } notified) {
            decision = decision with { Notified = notified };
        }

        return request with { Decision = decision, History = history };
    }

    internal static AccessRequestRecord? Withdraw(AccessRequestRecord request, AccessRequestPerson by, DateTimeOffset now)
    {
        if (request.Decision is null) {
            return null;
        }

        return request with
        {
            Status = AccessRequestStatus.Pending,
            Decision = null,
            History = [.. request.History, new AccessRequestHistoryRecord { Event = AccessHistoryEvent.Withdrawn, At = Seconds(now), By = by }],
        };
    }

    /// <summary>Whole seconds, as everything else stored, so the stored and returned values agree to the digit.</summary>
    private static DateTimeOffset Seconds(DateTimeOffset instant) => DateTimeOffset.FromUnixTimeSeconds(instant.ToUnixTimeSeconds());
}
