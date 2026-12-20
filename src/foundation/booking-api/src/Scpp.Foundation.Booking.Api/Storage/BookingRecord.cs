using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Storage;

internal sealed record BookingRecord
{
    public required string Id { get; init; }

    internal WebKeys.WebKeyRecord? WebKey { get; init; }

    public BookingStatus Status { get; init; } = BookingStatus.Requested;

    public BookingSource Source { get; init; } = BookingSource.Form;

    public required BookingRenter Renter { get; init; }

    public required string Building { get; init; }

    public required string GroupType { get; init; }

    public required DateOnly Date { get; init; }

    public required IReadOnlyList<string> Dayparts { get; init; }

    public required int Guests { get; init; }

    public required string Remarks { get; init; }

    public required DateTimeOffset SubmittedAt { get; init; }

    public required IReadOnlyList<BookingHistoryRecord> History { get; init; }

    /// <summary>Until the management pages ship, this mail is their only notice.</summary>
    public bool TeamNotified { get; init; }

    public DateTimeOffset? NotificationClaimedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    internal bool IsBeingAnnounced(DateTimeOffset now) => NotificationClaimedAt is { } claimed && claimed + BookingNotification.ClaimLease > now;

    internal bool IsSameSubmissionAs(BookingRecord other) =>
        Renter == other.Renter && Building == other.Building && GroupType == other.GroupType && Date == other.Date &&
        Guests == other.Guests && Remarks == other.Remarks && Dayparts.SequenceEqual(other.Dayparts, StringComparer.Ordinal);
}
