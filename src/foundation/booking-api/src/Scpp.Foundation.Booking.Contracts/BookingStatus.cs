using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>
/// Where a booking stands. Only <see cref="Approved"/> and <see cref="Completed"/> bookings hold their dayparts; the others hold
/// nothing, so several requests for the same daypart can exist side by side.
/// </summary>
[JsonConverter(typeof(StrictStringEnumConverter<BookingStatus>))]
public enum BookingStatus
{
    /// <summary>Submitted by a renter or added by a manager; not yet decided. Holds nothing.</summary>
    [JsonStringEnumMemberName("requested")]
    Requested,

    /// <summary>The board accepted the date. Holds its dayparts.</summary>
    [JsonStringEnumMemberName("approved")]
    Approved,

    /// <summary>The renter signed the agreement and paid. Holds its dayparts.</summary>
    [JsonStringEnumMemberName("completed")]
    Completed,

    /// <summary>The board declined it. Holds nothing.</summary>
    [JsonStringEnumMemberName("rejected")]
    Rejected,

    /// <summary>Cancelled by the renter or the board, at any stage. Holds nothing.</summary>
    [JsonStringEnumMemberName("cancelled")]
    Cancelled,
}
