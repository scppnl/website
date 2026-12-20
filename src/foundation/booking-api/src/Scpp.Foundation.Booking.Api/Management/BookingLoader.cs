using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Booking.Api.Management;

internal sealed class BookingLoader(IBookingStore store, TimeProvider clock)
{
    internal async Task<(StoredBooking? Stored, ApiErrorResult? Problem)> LoadAsync(string id, string? ifMatch, CancellationToken cancellationToken)
    {
        if (ManagementResults.RevisionOf(ifMatch) is not { } revision) {
            return (null, ManagementResults.PreconditionRequired());
        }

        var stored = BookingIds.IsValid(id) ? await store.GetAsync(id, cancellationToken) : null;
        if (stored is null) {
            return (null, ApiResults.NotFound("Reservation not found."));
        }

        if (stored.UpdateTime != revision) {
            return (null, ManagementResults.Stale());
        }

        return stored.Booking.WebKey?.ClaimUntil > clock.GetUtcNow()
            ? (null, ManagementResults.WebKeyBusy())
            : (stored, null);
    }
}
