using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Dayparts;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>The reads of the management page: the list of reservations and one reservation. Managers only.</summary>
internal sealed class BookingReadEndpoint(IBookingStore store, BookingDtoFactory dtos, ILogger<BookingReadEndpoint> logger)
{
    /// <summary>
    /// <c>GET /bookings</c>: the reservations, optionally of one <c>status</c>, by date, then first daypart, then submission time and
    /// id. An unknown status is 400. Not paged: the venue has a few hundred reservations at most, and they expire.
    /// </summary>
    internal async Task<Results<ApiResult<BookingDto[]>, ApiErrorResult>> ListAsync(string? status, CancellationToken cancellationToken)
    {
        BookingStatus? wanted = null;
        if (status is not null) {
            if (!EnumWireName.TryParse(status, BookingJsonContext.Default.BookingStatus, out var parsed)) {
                return ApiResults.Validation(new Dictionary<string, string[]> { ["status"] = ["Choose requested, approved, completed, rejected or cancelled."] });
            }

            wanted = parsed;
        }

        try {
            var bookings = await store.ListAsync(wanted, cancellationToken);
            var ordered = bookings.OrderBy(Order).ThenBy(stored => stored.Booking.SubmittedAt).ThenBy(stored => stored.Booking.Id, StringComparer.Ordinal).ToList();
            return ApiResults.Ok(await dtos.CreateAllAsync(ordered, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDtoArray);
        } catch (FirestoreException exception) {
            logger.LogError(exception, "Bookings could not be listed: {FailureCategory}", exception.Category);
            return ApiResults.Unavailable(ManagementResults.StoreFailedMessage);
        }
    }

    /// <summary><c>GET /bookings/{id}</c>: one reservation with its history and revision, 404 when there is none.</summary>
    internal async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> GetAsync(string id, CancellationToken cancellationToken)
    {
        try {
            var stored = BookingIds.IsValid(id) ? await store.GetAsync(id, cancellationToken) : null;
            return stored is null
                ? ApiResults.NotFound("Reservation not found.")
                : ApiResults.Ok(await dtos.CreateDetailAsync(stored, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDto);
        } catch (FirestoreException exception) {
            logger.LogError(exception, "Booking {BookingId} could not be read: {FailureCategory}", id, exception.Category);
            return ApiResults.Unavailable(ManagementResults.StoreFailedMessage);
        }
    }

    private static (DateOnly Date, int Daypart) Order(StoredBooking stored) =>
        (stored.Booking.Date, stored.Booking.Dayparts.Select(DaypartCatalog.OrderOf).DefaultIfEmpty(int.MaxValue).Min());
}
