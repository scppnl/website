using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

[JsonConverter(typeof(StrictStringEnumConverter<BookingSource>))]
public enum BookingSource
{
    [JsonStringEnumMemberName("form")]
    Form,

    [JsonStringEnumMemberName("manager")]
    Manager,
}
