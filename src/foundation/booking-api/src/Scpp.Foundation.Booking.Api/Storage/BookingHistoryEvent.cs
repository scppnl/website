using System.Text.Json.Serialization;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>What happened to a booking.</summary>
[JsonConverter(typeof(StrictStringEnumConverter<BookingHistoryEvent>))]
internal enum BookingHistoryEvent
{
    [JsonStringEnumMemberName("submitted")]
    Submitted,
}
