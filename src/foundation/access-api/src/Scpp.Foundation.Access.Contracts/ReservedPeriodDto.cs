using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>The ids are opaque and are never part of what every member may see (<c>GET /access/blocked-periods</c>).</summary>
public sealed class ReservedPeriodDto
{
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }

    public required IReadOnlyList<string> BookingIds { get; init; }
}
