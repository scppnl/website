using Scpp.Foundation.Booking.Api.AccessConflicts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>The cases the access API's tests have too: both APIs work out what a reservation keeps members out of, and must agree.</summary>
[TestClass]
public sealed class BlockedPeriodTests
{
    [TestMethod]
    public void TheDaypartsOfADayBlockTheSamePeriodsInBothApis()
    {
        foreach (var item in BlockedPeriodCases.Periods) {
            var expected = item.Expected.Select(period => new BlockedPeriod(BlockedPeriodCases.Instant(period.Start), BlockedPeriodCases.Instant(period.End)));

            CollectionAssert.AreEqual(expected.ToArray(), BlockedPeriods.For(DateOnly.Parse(item.Date), item.Dayparts).ToArray(), item.Name);
        }
    }

    [TestMethod]
    public void ARequestOverlapsTheSameWayInBothApis()
    {
        foreach (var item in BlockedPeriodCases.Overlaps) {
            var overlaps = BlockedPeriods.For(DateOnly.Parse(item.Date), item.Dayparts)
                .Any(period => period.Overlaps(BlockedPeriodCases.Instant(item.Start), BlockedPeriodCases.Instant(item.End)));

            Assert.AreEqual(item.Overlaps, overlaps, item.Name);
        }
    }

    [TestMethod]
    public void ADaypartThatDoesNotExistBlocksNothing()
    {
        Assert.IsEmpty(BlockedPeriods.For(new DateOnly(2026, 12, 28), ["nacht", "Ochtend"]));
    }
}
