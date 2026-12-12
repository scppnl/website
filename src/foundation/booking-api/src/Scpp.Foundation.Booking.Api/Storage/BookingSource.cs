using System.Text.Json.Serialization;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>How a booking came in.</summary>
[JsonConverter(typeof(StrictStringEnumConverter<BookingSource>))]
internal enum BookingSource
{
    /// <summary>Through the booking form on the website.</summary>
    [JsonStringEnumMemberName("form")]
    Form,
}
