namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>How long a booking, or its slots, are kept: until three months after a day has ended at the venue.</summary>
internal static class BookingRetention
{
    internal const int Months = 3;

    /// <summary>The last day a booking can be for: the end of the day three months after it is still a date that can be represented.</summary>
    internal static readonly DateOnly LastSupportedDay = DateOnly.MaxValue.AddDays(-1).AddMonths(-Months);

    /// <summary>
    /// The <c>expiresAt</c> of a document: the end of the day three months after <paramref name="day"/>, in the venue's time zone.
    /// A booking passes its own date. A rejected or cancelled booking passes the day of that decision instead. Firestore's
    /// time-to-live policy deletes the document some time after that.
    /// </summary>
    internal static DateTimeOffset ExpiresAt(DateOnly day) => VenueTime.At(day.AddMonths(Months).AddDays(1), TimeOnly.MinValue);
}
