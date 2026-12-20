using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>Only <see cref="Approved"/> and <see cref="Completed"/> bookings hold their dayparts; the others hold nothing, so several requests for the same daypart can exist side by side.</summary>
[JsonConverter(typeof(StrictStringEnumConverter<BookingStatus>))]
public enum BookingStatus
{
    [JsonStringEnumMemberName("requested")]
    Requested,

    [JsonStringEnumMemberName("approved")]
    Approved,

    [JsonStringEnumMemberName("completed")]
    Completed,

    [JsonStringEnumMemberName("rejected")]
    Rejected,

    [JsonStringEnumMemberName("cancelled")]
    Cancelled,
}
