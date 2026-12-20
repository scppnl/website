using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

internal sealed record ReservationWarning
{
    internal static readonly ReservationWarning None = new();

    internal static readonly ReservationWarning NotChecked = new() { Unavailable = true };

    internal IReadOnlyList<ReservedPeriodDto>? Periods { get; init; }

    internal bool Unavailable { get; init; }
}
