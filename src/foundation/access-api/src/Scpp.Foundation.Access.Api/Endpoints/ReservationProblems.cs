using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>The answers for a request that clashes with a reservation. The code is what the request form tells apart.</summary>
internal static class ReservationProblems
{
    /// <summary>Nothing was saved: the period overlaps a time in which the clubhouse is rented. The blocked periods are at <c>GET /access/blocked-periods</c>.</summary>
    internal static ApiErrorResult PeriodReserved() =>
        ApiResults.Error(StatusCodes.Status409Conflict, "period-reserved",
            "The clubhouse is rented in that period, so no access can be requested for it. Choose another period.");

    /// <summary>The reservations could not be read, so nothing is allowed: a request is only stored when it is known to be free.</summary>
    internal static ApiErrorResult Unavailable() =>
        ApiResults.Unavailable("The reservations could not be checked");
}
