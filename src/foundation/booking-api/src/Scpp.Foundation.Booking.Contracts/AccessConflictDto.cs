using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>
/// An access request for a time in which the clubhouse is rented by a reservation. It says when and what stands, never who asked
/// or why: the booking API reads only the status and the period of an access request.
/// </summary>
public sealed class AccessConflictDto
{
    /// <summary>The opaque id of the access request, for a link to it. Only managers of access requests can open it.</summary>
    public required string RequestId { get; init; }

    public required AccessConflictStatus Status { get; init; }

    /// <summary>When the access starts, as a UTC instant.</summary>
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    /// <summary>When the access ends, as a UTC instant.</summary>
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }
}
