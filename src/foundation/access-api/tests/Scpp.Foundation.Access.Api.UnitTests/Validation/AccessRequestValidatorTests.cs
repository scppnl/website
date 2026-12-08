using Scpp.Foundation.Access.Api.Validation;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Validation;

[TestClass]
public sealed class AccessRequestValidatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 18, 10, 0, TimeSpan.Zero);

    private static readonly AccessRequestValidator Validator = new(new FixedClock(Now));

    [TestMethod]
    public void AValidRequestHasNoErrors()
    {
        Assert.IsEmpty(Validator.Validate(Request()));
    }

    [TestMethod]
    public void AtLeastOneLockIsRequired()
    {
        var errors = Validator.Validate(Request(locks: []));

        CollectionAssert.AreEqual(new[] { "locks" }, errors.Keys.ToArray());
    }

    [TestMethod]
    public void ALockCannotBeChosenTwice()
    {
        var errors = Validator.Validate(Request(locks: [AccessLockId.WarehouseInnerDoor, AccessLockId.WarehouseInnerDoor]));

        CollectionAssert.AreEqual(new[] { "locks" }, errors.Keys.ToArray());
    }

    [TestMethod]
    public void TheStartMayBeJustBehindTheClock()
    {
        Assert.IsEmpty(Validator.Validate(Request(start: Now - AccessRequestValidator.StartGrace)));
    }

    [TestMethod]
    public void TheStartCannotBeLongPast()
    {
        var start = Now - AccessRequestValidator.StartGrace - TimeSpan.FromSeconds(1);

        var errors = Validator.Validate(Request(start: start, end: start.AddHours(2)));

        CollectionAssert.AreEqual(new[] { "start" }, errors.Keys.ToArray());
    }

    [TestMethod]
    public void TheEndMustBeAfterTheStart()
    {
        var start = Now.AddDays(1);

        Assert.AreEqual("end", Validator.Validate(Request(start: start, end: start)).Keys.Single());
        Assert.AreEqual("end", Validator.Validate(Request(start: start, end: start.AddMinutes(-1))).Keys.Single());
        Assert.IsEmpty(Validator.Validate(Request(start: start, end: start.AddMinutes(1))));
    }

    [TestMethod]
    public void TheEndCannotBeMoreThanTwoYearsAhead()
    {
        var start = Now.AddDays(1);

        Assert.IsEmpty(Validator.Validate(Request(start: start, end: Now + AccessRequestValidator.MaxAhead)));
        Assert.AreEqual("end", Validator.Validate(Request(start: start, end: Now + AccessRequestValidator.MaxAhead + TimeSpan.FromSeconds(1))).Keys.Single());
        Assert.AreEqual("end", Validator.Validate(Request(start: start, end: DateTimeOffset.MaxValue)).Keys.Single());
    }

    [TestMethod]
    [DataRow("123456789", false)]
    [DataRow("1234567890", true)]
    [DataRow("  123456789  ", false)]
    [DataRow("          ", false)]
    [DataRow("", false)]
    public void TheReasonHasAMinimumLengthWithoutPadding(string reason, bool valid)
    {
        Assert.AreEqual(valid, Validator.Validate(Request(reason: reason)).Count == 0);
    }

    [TestMethod]
    public void TheReasonHasAMaximumLength()
    {
        Assert.IsEmpty(Validator.Validate(Request(reason: new string('x', AccessRequestValidator.ReasonMaxLength))));
        Assert.AreEqual("reason", Validator.Validate(Request(reason: new string('x', AccessRequestValidator.ReasonMaxLength + 1))).Keys.Single());
    }

    [TestMethod]
    public void EveryProblemIsReportedAtOnce()
    {
        var errors = Validator.Validate(Request(locks: [], start: Now.AddDays(-2), end: Now.AddDays(-3), reason: "kort"));

        CollectionAssert.AreEquivalent(new[] { "locks", "start", "end", "reason" }, errors.Keys.ToArray());
    }

    [TestMethod]
    public void TheStartCannotBeInTheHourThatOccursTwice()
    {
        var errors = Validator.Validate(Request(start: DateTimeOffset.Parse("2027-10-31T00:30:00Z"), end: DateTimeOffset.Parse("2027-10-31T08:00:00Z")));

        CollectionAssert.AreEqual(new[] { "start" }, errors.Keys.ToArray());
    }

    [TestMethod]
    public void TheEndCannotBeInTheHourThatOccursTwice()
    {
        var errors = Validator.Validate(Request(start: DateTimeOffset.Parse("2027-10-30T20:00:00Z"), end: DateTimeOffset.Parse("2027-10-31T01:15:00Z")));

        CollectionAssert.AreEqual(new[] { "end" }, errors.Keys.ToArray());
    }

    [TestMethod]
    public void APeriodAcrossTheRepeatedHourIsValidWhenItsEndsAreNot()
    {
        Assert.IsEmpty(Validator.Validate(Request(start: DateTimeOffset.Parse("2027-10-30T20:00:00Z"), end: DateTimeOffset.Parse("2027-10-31T08:00:00Z"))));
    }

    private static SubmitAccessRequestDto Request(
        IReadOnlyList<AccessLockId>? locks = null, DateTimeOffset? start = null, DateTimeOffset? end = null, string reason = "Winterkamp welpen: opbouw.")
    {
        var from = start ?? Now.AddDays(3);
        return new() { Locks = locks ?? [AccessLockId.FrontDoorLargeBuilding], Start = from, End = end ?? from.AddHours(6), Reason = reason };
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
