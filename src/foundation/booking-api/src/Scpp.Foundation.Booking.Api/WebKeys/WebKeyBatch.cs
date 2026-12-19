using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>Processes persisted work when invoked by a Cloud Run job.</summary>
internal sealed class WebKeyBatch(IBookingStore store, WebKeyWorkflow webKeys, ILogger<WebKeyBatch> logger)
{
    internal async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        var bookings = await store.ListAsync(null, cancellationToken);
        var pending = bookings.Where(webKeys.ShouldProcess)
            .OrderBy(item => item.Booking.WebKey?.Status is "revoking" or "revocation-failed" ? 0 : 1)
            .ThenBy(item => item.Booking.Date);
        var ok = true;
        foreach (var booking in pending) {
            try {
                await webKeys.ProcessAsync(booking, cancellationToken);
            } catch (FirestoreException exception) {
                ok = false;
                logger.LogWarning(exception, "WebKey processing for reservation {BookingId} could not be stored ({FailureCategory})",
                    booking.Booking.Id, exception.Category);
            }
        }

        return ok;
    }
}
