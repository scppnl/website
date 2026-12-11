using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>
/// A time in which the clubhouse is rented, so no access can be requested for it: the rented hours plus an hour on each side. It
/// says nothing about who rents it or what.
/// </summary>
public sealed class BlockedPeriodDto
{
    /// <summary>When the blocked period starts, as a UTC instant.</summary>
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    /// <summary>When the blocked period ends, as a UTC instant. After <see cref="Start"/>; a request may start at this instant.</summary>
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }
}
