using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>How a booking came in.</summary>
[JsonConverter(typeof(StrictStringEnumConverter<BookingSource>))]
public enum BookingSource
{
    /// <summary>Through the booking form on the website.</summary>
    [JsonStringEnumMemberName("form")]
    Form,

    /// <summary>Added by a manager, for a booking that came in by phone or mail.</summary>
    [JsonStringEnumMemberName("manager")]
    Manager,
}
