using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

[JsonConverter(typeof(StrictStringEnumConverter<AccessConflictStatus>))]
public enum AccessConflictStatus
{
    [JsonStringEnumMemberName("pending")]
    Pending,

    [JsonStringEnumMemberName("approved")]
    Approved,
}
