namespace Scpp.Foundation.Booking.Api.Storage;

internal static class BookingRetention
{
    internal const int Months = 3;

    /// <summary>The end of the day three months after it is still a date that can be represented.</summary>
    internal static readonly DateOnly LastSupportedDay = DateOnly.MaxValue.AddDays(-1).AddMonths(-Months);

    internal static DateTimeOffset ExpiresAt(DateOnly day) => VenueTime.At(day.AddMonths(Months).AddDays(1), TimeOnly.MinValue);
}
