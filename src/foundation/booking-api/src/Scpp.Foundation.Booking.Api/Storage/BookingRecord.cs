using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>A booking as it is stored in <c>booking-requests/{id}</c>.</summary>
internal sealed record BookingRecord
{
    /// <summary>The document id: the <c>submissionId</c> of the form.</summary>
    public required string Id { get; init; }

    internal WebKeys.WebKeyRecord? WebKey { get; init; }

    public BookingStatus Status { get; init; } = BookingStatus.Requested;

    public BookingSource Source { get; init; } = BookingSource.Form;

    public required BookingRenter Renter { get; init; }

    /// <summary><c>groot</c>, <c>klein</c>, <c>beide</c> or <c>terrein</c>.</summary>
    public required string Building { get; init; }

    public required string GroupType { get; init; }

    /// <summary>The day that is rented.</summary>
    public required DateOnly Date { get; init; }

    /// <summary>The rented dayparts, in day order, without duplicates.</summary>
    public required IReadOnlyList<string> Dayparts { get; init; }

    public required int Guests { get; init; }

    public required string Remarks { get; init; }

    /// <summary>When the API received the booking (UTC).</summary>
    public required DateTimeOffset SubmittedAt { get; init; }

    /// <summary>What happened to the booking, oldest first.</summary>
    public required IReadOnlyList<BookingHistoryRecord> History { get; init; }

    /// <summary>Whether the rental team's mail was accepted by Gmail. Until the management pages ship, this mail is their only notice.</summary>
    public bool TeamNotified { get; init; }

    /// <summary>
    /// When a request took the claim on the mail to the rental team; null when nobody holds it. It is set before Gmail is called,
    /// and removed again once the mail is accepted or failed.
    /// </summary>
    public DateTimeOffset? NotificationClaimedAt { get; init; }

    /// <summary>When Firestore's time-to-live policy deletes the document.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>Whether a request holds a claim on the mail that has not run out at <paramref name="now"/>.</summary>
    internal bool IsBeingAnnounced(DateTimeOffset now) => NotificationClaimedAt is { } claimed && claimed + BookingNotification.ClaimLease > now;

    /// <summary>Whether another submission has the same booking and renter fields, which makes it a retry of this one.</summary>
    internal bool IsSameSubmissionAs(BookingRecord other) =>
        Renter == other.Renter && Building == other.Building && GroupType == other.GroupType && Date == other.Date &&
        Guests == other.Guests && Remarks == other.Remarks && Dayparts.SequenceEqual(other.Dayparts, StringComparer.Ordinal);
}
