using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Reservations;

/// <summary>What a held daypart blocks: an hour before and after, joined where the windows meet.</summary>
[TestClass]
public sealed class BlockedPeriodsTests
{
    private static readonly DateOnly Saturday = new(2027, 3, 13);

    private static BookedSlot Daypart(DateOnly day, int startHour, int endHour) =>
        new(FakeBookedSlots.At(day.Year, day.Month, day.Day, startHour), FakeBookedSlots.At(day.Year, day.Month, day.Day, endHour), "booking-1");

    private static BlockedPeriod Period(DateOnly day, int startHour, int endHour) =>
        new(FakeBookedSlots.At(day.Year, day.Month, day.Day, startHour), FakeBookedSlots.At(day.Year, day.Month, day.Day, endHour), ["booking-1"]);

    [TestMethod]
    public void NothingHeldBlocksNothing()
    {
        Assert.IsEmpty(BlockedPeriods.From([]));
    }

    [TestMethod]
    [DataRow(8, 12, 7, 13, DisplayName = "ochtend")]
    [DataRow(12, 17, 11, 18, DisplayName = "middag")]
    [DataRow(17, 22, 16, 23, DisplayName = "avond")]
    public void OneDaypartBlocksAnHourOnEachSide(int startHour, int endHour, int blockedFrom, int blockedTo)
    {
        var periods = BlockedPeriods.From([Daypart(Saturday, startHour, endHour)]);

        CollectionAssert.AreEqual(new[] { Period(Saturday, blockedFrom, blockedTo) }, periods.ToArray());
    }

    [TestMethod]
    public void OchtendAndMiddagJoinUpIntoOnePeriod()
    {
        var periods = BlockedPeriods.From([Daypart(Saturday, 8, 12), Daypart(Saturday, 12, 17)]);

        CollectionAssert.AreEqual(new[] { Period(Saturday, 7, 18) }, periods.ToArray());
    }

    [TestMethod]
    public void AJoinedPeriodNamesEachReservationOnceInTheOrderOfTheirDayparts()
    {
        BookedSlot Held(int startHour, int endHour, string id) =>
            new(FakeBookedSlots.At(2027, 3, 13, startHour), FakeBookedSlots.At(2027, 3, 13, endHour), id);

        var periods = BlockedPeriods.From([Held(17, 22, "c"), Held(8, 12, "a"), Held(12, 17, "a"), Held(20, 22, "c")]);

        Assert.HasCount(1, periods);
        CollectionAssert.AreEqual(new[] { "a", "c" }, periods[0].BookingIds.ToArray());
    }

    [TestMethod]
    public void MiddagAndAvondJoinUpIntoOnePeriod()
    {
        var periods = BlockedPeriods.From([Daypart(Saturday, 12, 17), Daypart(Saturday, 17, 22)]);

        CollectionAssert.AreEqual(new[] { Period(Saturday, 11, 23) }, periods.ToArray());
    }

    [TestMethod]
    public void OchtendAndAvondStaySeparateWithAGapInBetween()
    {
        var periods = BlockedPeriods.From([Daypart(Saturday, 17, 22), Daypart(Saturday, 8, 12)]);

        CollectionAssert.AreEqual(new[] { Period(Saturday, 7, 13), Period(Saturday, 16, 23) }, periods.ToArray(), "sorted by start, whatever the order they came in");
    }

    [TestMethod]
    public void WindowsThatOnlyTouchAreJoined()
    {
        // Ends at 13:00 and starts at 13:00: no time in between to let through.
        var periods = BlockedPeriods.From([Daypart(Saturday, 8, 12), Daypart(Saturday, 14, 17)]);

        CollectionAssert.AreEqual(new[] { Period(Saturday, 7, 18) }, periods.ToArray());
    }

    [TestMethod]
    public void BackToBackRentersAreOnePeriodAndNotTwo()
    {
        // The same dayparts, whoever rents them: one renter in the morning and another in the afternoon.
        var periods = BlockedPeriods.From([Daypart(Saturday, 12, 17), Daypart(Saturday, 8, 12)]);

        Assert.HasCount(1, periods);
        Assert.AreEqual(Period(Saturday, 7, 18), periods[0]);
    }

    [TestMethod]
    public void DaysNeverJoin()
    {
        var sunday = Saturday.AddDays(1);

        var periods = BlockedPeriods.From([Daypart(sunday, 8, 12), Daypart(Saturday, 17, 22)]);

        CollectionAssert.AreEqual(new[] { Period(Saturday, 16, 23), Period(sunday, 7, 13) }, periods.ToArray(), "the evening ends at 23:00, the morning after starts at 07:00");
    }

    [TestMethod]
    public void AnHourIsAnHourOfRealTimeWhereSummerTimeStarts()
    {
        // On 28 March 2027 the clock jumps from 02:00 to 03:00. A held night from midnight to 08:00 lasts seven hours.
        var start = FakeBookedSlots.At(2027, 3, 28, 0);
        var end = FakeBookedSlots.At(2027, 3, 28, 8);

        var period = BlockedPeriods.From([new BookedSlot(start, end, "booking-1")]).Single();

        Assert.AreEqual(TimeSpan.FromHours(7), end - start);
        Assert.AreEqual(start - TimeSpan.FromHours(1), period.Start);
        Assert.AreEqual(end + TimeSpan.FromHours(1), period.End);
        Assert.AreEqual(TimeSpan.FromHours(9), period.End - period.Start);
    }

    [TestMethod]
    public void AnHourIsAnHourOfRealTimeWhereSummerTimeEnds()
    {
        // On 31 October 2027 the clock goes back from 03:00 to 02:00. A held night from midnight to 08:00 lasts nine hours.
        var start = FakeBookedSlots.At(2027, 10, 31, 0);
        var end = FakeBookedSlots.At(2027, 10, 31, 8);

        var period = BlockedPeriods.From([new BookedSlot(start, end, "booking-1")]).Single();

        Assert.AreEqual(TimeSpan.FromHours(9), end - start);
        Assert.AreEqual(TimeSpan.FromHours(11), period.End - period.Start);
    }

    [TestMethod]
    [DataRow(2027, 3, 28, DisplayName = "the day summer time starts")]
    [DataRow(2027, 10, 31, DisplayName = "the day summer time ends")]
    public void DaypartsOnADayTheClockChangesStillBlockFromSevenToEighteen(int year, int month, int day)
    {
        var date = new DateOnly(year, month, day);

        var periods = BlockedPeriods.From([Daypart(date, 8, 12), Daypart(date, 12, 17)]);

        CollectionAssert.AreEqual(new[] { Period(date, 7, 18) }, periods.ToArray());
    }

    [TestMethod]
    public void APeriodEndingWhereARequestStartsDoesNotOverlapIt()
    {
        var period = Period(Saturday, 7, 18);

        Assert.IsFalse(period.Overlaps(FakeBookedSlots.At(2027, 3, 13, 18), FakeBookedSlots.At(2027, 3, 13, 20)), "starts at the end");
        Assert.IsFalse(period.Overlaps(FakeBookedSlots.At(2027, 3, 13, 5), FakeBookedSlots.At(2027, 3, 13, 7)), "ends at the start");
        Assert.IsTrue(period.Overlaps(FakeBookedSlots.At(2027, 3, 13, 17, 59), FakeBookedSlots.At(2027, 3, 13, 20)));
        Assert.IsTrue(period.Overlaps(FakeBookedSlots.At(2027, 3, 13, 5), FakeBookedSlots.At(2027, 3, 13, 7, 1)));
        Assert.IsTrue(period.Overlaps(FakeBookedSlots.At(2027, 3, 13, 9), FakeBookedSlots.At(2027, 3, 13, 10)), "inside");
        Assert.IsTrue(period.Overlaps(FakeBookedSlots.At(2027, 3, 12, 9), FakeBookedSlots.At(2027, 3, 14, 10)), "around");
    }
}
