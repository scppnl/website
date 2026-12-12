namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>The Firestore collections of the booking API. Both have a time-to-live policy on <c>expiresAt</c>.</summary>
internal static class BookingCollections
{
    /// <summary>The bookings, one document per submission.</summary>
    internal const string Bookings = "booking-requests";

    /// <summary>One document per held daypart, without personal data. The access API reads it from pull request 3 on.</summary>
    internal const string Slots = "booking-slots";
}
