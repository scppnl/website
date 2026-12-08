using Scpp.Foundation.Access.Api.Bold;

namespace Scpp.Foundation.Access.Api.UnitTests.Bold;

/// <summary>A request's period as Bold takes it: local dates and times of the venue, whatever the zone of the server.</summary>
[TestClass]
public sealed class BoldSharePeriodTests
{
    [TestMethod]
    [DataRow("2030-01-15T07:00:00Z", "2030-01-15T13:30:00Z", "2030-01-15", "08:00:00", "2030-01-15", "14:30:00")]
    [DataRow("2030-07-15T07:00:00Z", "2030-07-15T13:30:00Z", "2030-07-15", "09:00:00", "2030-07-15", "15:30:00")]
    public void TheTimesAreAmsterdamTimeInWinterAndInSummer(string start, string end, string startDate, string startTime, string endDate, string endTime)
    {
        var period = BoldSharePeriod.Of(DateTimeOffset.Parse(start), DateTimeOffset.Parse(end));

        Assert.AreEqual(new BoldSharePeriod(startDate, startTime, endDate, endTime), period);
    }

    [TestMethod]
    public void APeriodThatEndsAfterMidnightEndsOnTheNextLocalDate()
    {
        // 23:30 in the evening in Amsterdam is 21:30 UTC in summer; three hours later it is the next local day.
        var period = BoldSharePeriod.Of(DateTimeOffset.Parse("2030-07-10T21:30:00Z"), DateTimeOffset.Parse("2030-07-11T00:30:00Z"));

        Assert.AreEqual(new BoldSharePeriod("2030-07-10", "23:30:00", "2030-07-11", "02:30:00"), period);
    }

    [TestMethod]
    [DataRow("2027-10-30T23:59:00Z", false)]
    [DataRow("2027-10-31T00:00:00Z", true)]
    [DataRow("2027-10-31T01:00:00Z", true)]
    [DataRow("2027-10-31T01:59:00Z", true)]
    [DataRow("2027-10-31T02:00:00Z", false)]
    [DataRow("2027-03-28T01:30:00Z", false)]
    public void OnlyAnInstantInTheHourThatOccursTwiceCannotBeSent(string instant, bool ambiguous)
    {
        // The clocks go back on 2027-10-31 at 01:00 UTC, so local 02:00 to 03:00 (00:00 to 02:00 UTC) happens twice.
        var at = DateTimeOffset.Parse(instant);

        Assert.AreEqual(!ambiguous, BoldSharePeriod.IsRepresentable(at, at.AddDays(1)), "start");
        Assert.AreEqual(!ambiguous, BoldSharePeriod.IsRepresentable(at.AddDays(-1), at), "end");
    }

    [TestMethod]
    public void APeriodAcrossTheRepeatedHourIsFineWhenItsEndsAreNotInIt()
    {
        Assert.IsTrue(BoldSharePeriod.IsRepresentable(DateTimeOffset.Parse("2027-10-30T20:00:00Z"), DateTimeOffset.Parse("2027-10-31T08:00:00Z")));
    }

    [TestMethod]
    public void ThePeriodAcrossTheClockChangeKeepsItsLocalTimes()
    {
        // The clocks go forward on 2030-03-31 at 01:00 UTC: 01:30 local (CET) to 03:30 local (CEST) is one hour long.
        var period = BoldSharePeriod.Of(DateTimeOffset.Parse("2030-03-31T00:30:00Z"), DateTimeOffset.Parse("2030-03-31T01:30:00Z"));

        Assert.AreEqual(new BoldSharePeriod("2030-03-31", "01:30:00", "2030-03-31", "03:30:00"), period);
    }
}
