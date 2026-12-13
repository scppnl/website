using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>
/// A time in which the clubhouse is rented that overlaps an access request, as the managers see it on the request: the same period
/// as <see cref="BlockedPeriodDto"/>, with the ids of the reservations that make it up so the rental team can open them. The
/// ids are opaque and are never part of what every member may see (<c>GET /access/blocked-periods</c>).
/// </summary>
public sealed class ReservedPeriodDto
{
    /// <summary>When the period starts, as a UTC instant.</summary>
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    /// <summary>When the period ends, as a UTC instant. After <see cref="Start"/>.</summary>
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }

    /// <summary>The ids of the reservations whose dayparts make up the period, the booking API's own ids, to open them with. At least one.</summary>
    public required IReadOnlyList<string> BookingIds { get; init; }
}
