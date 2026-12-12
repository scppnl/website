namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>How the mail to the rental team is claimed, so two requests for one booking never both send it.</summary>
internal static class BookingNotification
{
    /// <summary>The booking field that holds the claim: when the request that is sending the mail took it.</summary>
    internal const string ClaimField = "notificationClaimedAt";

    /// <summary>
    /// How long a claim holds. The mail has a 15-second deadline, so a claim that is older than this was abandoned (the process
    /// died, or the release failed) and the next request may take it over.
    /// </summary>
    internal static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(2);
}
