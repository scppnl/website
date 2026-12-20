using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

[JsonConverter(typeof(StrictStringEnumConverter<BookingHistoryEvent>))]
public enum BookingHistoryEvent
{
    [JsonStringEnumMemberName("submitted")]
    Submitted,

    [JsonStringEnumMemberName("added")]
    Added,

    [JsonStringEnumMemberName("status-changed")]
    StatusChanged,

    [JsonStringEnumMemberName("undone")]
    Undone,

    [JsonStringEnumMemberName("edited")]
    Edited,
}
