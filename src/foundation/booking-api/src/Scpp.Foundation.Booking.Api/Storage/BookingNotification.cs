namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>So two requests for one booking never both send it.</summary>
internal static class BookingNotification
{
    internal const string ClaimField = "notificationClaimedAt";

    /// <summary>The mail has a 15-second deadline, so a claim that is older than this was abandoned (the process died, or the release failed) and the next request may take it over.</summary>
    internal static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(2);
}
