using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>What happened to a booking.</summary>
[JsonConverter(typeof(StrictStringEnumConverter<BookingHistoryEvent>))]
public enum BookingHistoryEvent
{
    /// <summary>The renter sent it through the form.</summary>
    [JsonStringEnumMemberName("submitted")]
    Submitted,

    /// <summary>A manager added it by hand.</summary>
    [JsonStringEnumMemberName("added")]
    Added,

    /// <summary>A manager changed the status.</summary>
    [JsonStringEnumMemberName("status-changed")]
    StatusChanged,

    /// <summary>A manager took the latest status change back.</summary>
    [JsonStringEnumMemberName("undone")]
    Undone,

    /// <summary>A manager changed the details. The entry holds no values.</summary>
    [JsonStringEnumMemberName("edited")]
    Edited,
}
