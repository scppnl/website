using Scpp.Foundation.Booking.Api.Storage;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BookingRetentionTests
{
    [TestMethod]
    [DataRow("2027-03-13", "2027-06-13T22:00:00Z", DisplayName = "Summer time: the day ends at 00:00 CEST, which is 22:00 UTC")]
    [DataRow("2027-09-30", "2027-12-30T23:00:00Z", DisplayName = "Winter time: the day ends at 00:00 CET, which is 23:00 UTC")]
    [DataRow("2027-11-30", "2028-02-29T23:00:00Z", DisplayName = "A month that is shorter clamps to its last day")]
    [DataRow("2026-12-31", "2027-03-31T22:00:00Z", DisplayName = "The offset is the one of the day it ends, not of the booking")]
    public void ExpiresAtTheEndOfTheDayThreeMonthsAfterTheDayAtTheVenue(string day, string expected)
    {
        var expiresAt = BookingRetention.ExpiresAt(DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture));

        Assert.AreEqual(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), expiresAt);
        Assert.AreEqual(TimeSpan.Zero, expiresAt.Offset);
    }

    [TestMethod]
    public void TheLastSupportedDayStillHasAnExpiryAndTheNextDayWouldOverflow()
    {
        var last = BookingRetention.LastSupportedDay;

        Assert.AreEqual(new DateOnly(9999, 9, 30), last);
        Assert.AreEqual(TimeSpan.Zero, BookingRetention.ExpiresAt(last).Offset);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BookingRetention.ExpiresAt(last.AddDays(1)));
    }

    [TestMethod]
    public void AnyDayCanBePassedSoARejectedBookingExpiresThreeMonthsAfterItsDecision()
    {
        Assert.AreEqual(BookingRetention.ExpiresAt(new DateOnly(2027, 1, 5)), BookingRetention.ExpiresAt(new DateOnly(2027, 1, 5)));
        Assert.IsLessThan(BookingRetention.ExpiresAt(new DateOnly(2027, 1, 6)), BookingRetention.ExpiresAt(new DateOnly(2027, 1, 5)));
    }
}
