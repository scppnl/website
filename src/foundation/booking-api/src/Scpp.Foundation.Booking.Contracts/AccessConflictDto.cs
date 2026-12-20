using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>Never says who asked or why: the booking API reads only the status and the period of an access request.</summary>
public sealed class AccessConflictDto
{
    public required string RequestId { get; init; }

    public required AccessConflictStatus Status { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }
}
