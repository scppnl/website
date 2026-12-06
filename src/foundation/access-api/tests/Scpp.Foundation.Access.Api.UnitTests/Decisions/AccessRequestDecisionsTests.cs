using Scpp.Foundation.Access.Api.Decisions;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Decisions;

/// <summary>What a decision does to a request, without any HTTP or storage around it.</summary>
[TestClass]
public sealed class AccessRequestDecisionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 22, 17, 987, TimeSpan.Zero);
    private static readonly AccessRequestPerson Jan = new("jan@scpp.nl", "Jan de Vries");

    [TestMethod]
    public void ApprovingAPendingRequestSetsTheStatusDecisionAndHistory()
    {
        var change = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Approved, "Akkoord.", Jan, Now);

        Assert.IsTrue(change.Changed);
        Assert.AreEqual(AccessRequestStatus.Approved, change.Request.Status);
        var decision = change.Request.Decision!;
        Assert.AreEqual(AccessDecisionOutcome.Approved, decision.Outcome);
        Assert.AreEqual(Jan, decision.By);
        Assert.AreEqual("Akkoord.", decision.Comment);
        Assert.IsFalse(decision.Notified);
        var entry = change.Request.History.Last();
        Assert.AreEqual(AccessHistoryEvent.Approved, entry.Event);
        Assert.AreEqual(decision.At, entry.At);
        Assert.IsFalse(entry.Revised);
        Assert.AreEqual(Jan, entry.By);
        Assert.AreEqual(false, entry.Notified);
    }

    [TestMethod]
    public void RejectingSetsTheRejectedStatusAndEvent()
    {
        var change = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Rejected, "", Jan, Now);

        Assert.AreEqual(AccessRequestStatus.Rejected, change.Request.Status);
        Assert.AreEqual(AccessHistoryEvent.Rejected, change.Request.History.Last().Event);
    }

    [TestMethod]
    public void TheTimeIsWholeSecondsAndTheCommentIsTrimmed()
    {
        var change = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Approved, "  Akkoord.\n", Jan, Now);

        Assert.AreEqual(new DateTimeOffset(2026, 12, 4, 9, 22, 17, TimeSpan.Zero), change.Request.Decision!.At);
        Assert.AreEqual("Akkoord.", change.Request.Decision.Comment);
    }

    [TestMethod]
    public void DecidingAgainWithAnotherOutcomeOrCommentIsARevisionAndKeepsEveryEarlierEntry()
    {
        var approved = AccessRequests.Decided(AccessDecisionOutcome.Approved, "Akkoord.");

        var otherOutcome = AccessRequestDecisions.Decide(approved, AccessDecisionOutcome.Rejected, "Akkoord.", Jan, Now);
        var otherComment = AccessRequestDecisions.Decide(approved, AccessDecisionOutcome.Approved, "Akkoord, tot 22:00.", Jan, Now);

        foreach (var change in new[] { otherOutcome, otherComment }) {
            Assert.IsTrue(change.Changed);
            Assert.AreEqual(3, change.Request.History.Count);
            Assert.IsTrue(change.Request.History.Last().Revised);
            CollectionAssert.AreEqual(approved.History.ToArray(), change.Request.History.Take(2).ToArray());
            Assert.AreEqual(Jan, change.Request.Decision!.By);
        }
    }

    [TestMethod]
    public void TheSameDecisionAgainIsNotAChangeEvenFromAnotherManagerOrWithPaddingAroundTheComment()
    {
        var approved = AccessRequests.Decided(AccessDecisionOutcome.Approved, "Akkoord.");

        var change = AccessRequestDecisions.Decide(approved, AccessDecisionOutcome.Approved, " Akkoord. ", Jan, Now);

        Assert.IsFalse(change.Changed);
        Assert.AreSame(approved, change.Request);
    }

    [TestMethod]
    public void WithdrawingMakesTheRequestPendingAndAddsAnEventWithoutTouchingTheRest()
    {
        var approved = AccessRequests.Decided(AccessDecisionOutcome.Approved);

        var withdrawn = AccessRequestDecisions.Withdraw(approved, Jan, Now)!;

        Assert.AreEqual(AccessRequestStatus.Pending, withdrawn.Status);
        Assert.IsNull(withdrawn.Decision);
        Assert.AreEqual(AccessHistoryEvent.Withdrawn, withdrawn.History.Last().Event);
        Assert.AreEqual(Jan, withdrawn.History.Last().By);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 4, 9, 22, 17, TimeSpan.Zero), withdrawn.History.Last().At);
        Assert.AreEqual(approved.Requester, withdrawn.Requester);
        Assert.AreEqual(approved.ExpiresAt, withdrawn.ExpiresAt);
        Assert.AreEqual(approved.History.Count + 1, withdrawn.History.Count);
    }

    [TestMethod]
    public void ThereIsNothingToWithdrawFromAPendingRequest() =>
        Assert.IsNull(AccessRequestDecisions.Withdraw(AccessRequests.Pending(), Jan, Now));

    [TestMethod]
    public void TheRequestGivenIsNeverChanged()
    {
        var pending = AccessRequests.Pending();

        _ = AccessRequestDecisions.Decide(pending, AccessDecisionOutcome.Approved, "Akkoord.", Jan, Now);

        Assert.AreEqual(AccessRequestStatus.Pending, pending.Status);
        Assert.IsNull(pending.Decision);
        Assert.HasCount(1, pending.History);
    }

    [TestMethod]
    public void MarkingTheMailSetsNotifiedOnTheDecisionAndItsHistoryEntry()
    {
        var decided = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Approved, "Akkoord.", Jan, Now).Request;

        var marked = AccessRequestDecisions.MarkNotified(decided, decided.Decision!)!;

        Assert.IsTrue(marked.Decision!.Notified);
        Assert.AreEqual(true, marked.History.Last().Notified);
        Assert.AreEqual(decided.Status, marked.Status);
        Assert.AreEqual(decided.Decision! with { Notified = true }, marked.Decision);
        Assert.IsNull(marked.History.First().Notified, "The submission has nothing to tell the requester.");
        Assert.AreEqual(decided.History.Count, marked.History.Count);
        Assert.IsFalse(decided.Decision!.Notified, "The request it was given is not changed.");
    }

    [TestMethod]
    public void MarkingARevisionLeavesTheEarlierEntriesAsTheyWere()
    {
        var first = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Approved, "Akkoord.", Jan, Now).Request;
        var mailed = AccessRequestDecisions.MarkNotified(first, first.Decision!)!;
        var revised = AccessRequestDecisions.Decide(mailed, AccessDecisionOutcome.Rejected, "Toch niet.", Jan, Now.AddHours(1)).Request;

        var marked = AccessRequestDecisions.MarkNotified(revised, revised.Decision!)!;

        CollectionAssert.AreEqual(new bool?[] { null, true, true }, marked.History.Select(entry => entry.Notified).ToArray());
        Assert.IsTrue(marked.History.Last().Revised);
        Assert.IsFalse(revised.History.Last().Notified, "Deciding again starts unnotified.");
    }

    [TestMethod]
    public void MarkingFindsNothingToMarkWhenTheDecisionIsNotTheOneThatWasMailed()
    {
        var sent = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Approved, "Akkoord.", Jan, Now).Request.Decision!;
        var otherOutcome = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Rejected, "Akkoord.", Jan, Now).Request;
        var otherComment = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Approved, "Anders.", Jan, Now).Request;
        var otherManager = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Approved, "Akkoord.", new("els@scpp.nl", "Els"), Now).Request;
        var later = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Approved, "Akkoord.", Jan, Now.AddMinutes(5)).Request;

        Assert.IsNull(AccessRequestDecisions.MarkNotified(otherOutcome, sent));
        Assert.IsNull(AccessRequestDecisions.MarkNotified(otherComment, sent));
        Assert.IsNull(AccessRequestDecisions.MarkNotified(otherManager, sent));
        Assert.IsNull(AccessRequestDecisions.MarkNotified(later, sent));
        Assert.IsNull(AccessRequestDecisions.MarkNotified(AccessRequests.Pending(), sent), "A withdrawn decision is not marked.");
    }

    [TestMethod]
    public void MarkingTwiceIsTheSameAsOnce()
    {
        var decided = AccessRequestDecisions.Decide(AccessRequests.Pending(), AccessDecisionOutcome.Approved, "Akkoord.", Jan, Now).Request;
        var once = AccessRequestDecisions.MarkNotified(decided, decided.Decision!)!;

        var twice = AccessRequestDecisions.MarkNotified(once, decided.Decision!)!;

        Assert.IsTrue(twice.Decision!.Notified);
        CollectionAssert.AreEqual(once.History.Select(entry => entry.Notified).ToArray(), twice.History.Select(entry => entry.Notified).ToArray());
    }
}
