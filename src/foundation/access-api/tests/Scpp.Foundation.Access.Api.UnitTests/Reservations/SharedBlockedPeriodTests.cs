using Scpp.Foundation.Access.Api.Reservations;

namespace Scpp.Foundation.Access.Api.UnitTests.Reservations;

/// <summary>The cases the booking API's tests have too: both APIs work out what a reservation keeps members out of, and must agree.</summary>
[TestClass]
public sealed class SharedBlockedPeriodTests
{
    private static readonly Dictionary<string, (string Start, string End)> Hours = new()
    {
        ["ochtend"] = ("08:00", "12:00"),
        ["middag"] = ("12:00", "17:00"),
        ["avond"] = ("17:00", "22:00"),
    };

    private static IReadOnlyList<BlockedPeriod> Blocked(string date, string[] dayparts) =>
        BlockedPeriods.From([.. dayparts.Select(daypart => new BookedSlot(
            BlockedPeriodCases.Instant($"{date}T{Hours[daypart].Start}"), BlockedPeriodCases.Instant($"{date}T{Hours[daypart].End}"), "booking-1"))]);

    [TestMethod]
    public void TheDaypartsOfADayBlockTheSamePeriodsInBothApis()
    {
        foreach (var item in BlockedPeriodCases.Periods) {
            var expected = item.Expected.Select(period => (BlockedPeriodCases.Instant(period.Start), BlockedPeriodCases.Instant(period.End)));

            CollectionAssert.AreEqual(expected.ToArray(), Blocked(item.Date, item.Dayparts).Select(period => (period.Start, period.End)).ToArray(), item.Name);
        }
    }

    [TestMethod]
    public void ARequestOverlapsTheSameWayInBothApis()
    {
        foreach (var item in BlockedPeriodCases.Overlaps) {
            var overlaps = Blocked(item.Date, item.Dayparts)
                .Any(period => period.Overlaps(BlockedPeriodCases.Instant(item.Start), BlockedPeriodCases.Instant(item.End)));

            Assert.AreEqual(item.Overlaps, overlaps, item.Name);
        }
    }
}
