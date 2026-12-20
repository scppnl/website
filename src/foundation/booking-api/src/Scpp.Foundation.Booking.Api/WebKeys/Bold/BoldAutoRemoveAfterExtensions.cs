namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

internal static class BoldAutoRemoveAfterExtensions
{
    /// <summary>
    /// The smallest value that still covers the end of the rental measured from now, on the safe side because Bold's own starting
    /// point is not documented. A rental more than a year ahead is not covered; the share, whose value counts from its own end, keeps
    /// <see cref="BoldAutoRemoveAfter.Week"/>.
    /// </summary>
    internal static BoldAutoRemoveAfter CoveringRentalEnd(DateTimeOffset rentalEnd, DateTimeOffset now)
    {
        var days = (rentalEnd - now).TotalDays;
        if (days <= 7) {
            return BoldAutoRemoveAfter.Week;
        }

        return days <= 28 ? BoldAutoRemoveAfter.Month : BoldAutoRemoveAfter.Year;
    }
}
