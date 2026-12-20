namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Both have a time-to-live policy on <c>expiresAt</c>.</summary>
internal static class BookingCollections
{
    internal const string Bookings = "booking-requests";

    /// <summary>Without personal data. The access API reads it from pull request 3 on.</summary>
    internal const string Slots = "booking-slots";
}
