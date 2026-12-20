namespace Scpp.Foundation.Booking.Api.AccessConflicts;

internal interface IAccessPeriodReader
{
    Task<IReadOnlyList<AccessPeriod>> ReadAsync(CancellationToken cancellationToken);
}
