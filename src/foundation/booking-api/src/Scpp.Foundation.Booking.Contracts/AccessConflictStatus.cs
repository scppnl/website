using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>Where an access request that conflicts with a reservation stands. Only the two statuses that give or may give access conflict.</summary>
[JsonConverter(typeof(StrictStringEnumConverter<AccessConflictStatus>))]
public enum AccessConflictStatus
{
    /// <summary>The request waits for a decision of the board.</summary>
    [JsonStringEnumMemberName("pending")]
    Pending,

    /// <summary>The board approved the request.</summary>
    [JsonStringEnumMemberName("approved")]
    Approved,
}
