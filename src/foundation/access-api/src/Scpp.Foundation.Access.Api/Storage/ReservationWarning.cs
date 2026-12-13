using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>What is known of the reservations that overlap an access request, for the warning a manager sees.</summary>
internal sealed record ReservationWarning
{
    /// <summary>No warning: nothing overlaps, or the request cannot conflict.</summary>
    internal static readonly ReservationWarning None = new();

    /// <summary>The reservations could not be read.</summary>
    internal static readonly ReservationWarning NotChecked = new() { Unavailable = true };

    /// <summary>The blocked periods that overlap the request; null when there are none, or when they could not be read.</summary>
    internal IReadOnlyList<ReservedPeriodDto>? Periods { get; init; }

    /// <summary>True when the reservations could not be read, so nothing is known.</summary>
    internal bool Unavailable { get; init; }
}
