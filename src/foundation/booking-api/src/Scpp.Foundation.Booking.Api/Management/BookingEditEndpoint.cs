using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.Validation;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Shared.Api.Authentication;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>The details of one reservation. Managers only.</summary>
internal sealed class BookingEditEndpoint(BookingLoader loader, BookingChanger changer, BookingRequestValidator validator, BookingDtoFactory dtos, TimeProvider clock, WebKeyWorkflow webKeys,
    ILogger<BookingEditEndpoint> logger)
{
    /// <summary>
    /// <c>PUT /bookings/{id}</c>: replaces all details of the reservation (renter, building, group type, date, dayparts, guests and
    /// remarks; not the status), validated like a new reservation except that a date in the past is fine when it is not changed.
    /// Dayparts of a reservation that holds them move with it: 409 <c>slot-taken</c> when another reservation holds one of the new
    /// ones. The history records that it was edited, and by whom, without the values. The same details again change nothing.
    /// 200 with the reservation and its new revision; 400, 404, 412, 428 or 503.
    /// </summary>
    internal async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> PutAsync(
        string id, BookingEditDto edit, string? ifMatch, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        try {
            var (stored, problem) = await loader.LoadAsync(id, ifMatch, cancellationToken);
            return problem is not null ? problem : await ApplyAsync(stored!, edit, user.EmailAddress() ?? "", cancellationToken);
        } catch (FirestoreException exception) {
            logger.LogError(exception, "Booking {BookingId} could not be edited: {FailureCategory}", id, exception.Category);
            return ApiResults.Unavailable(ManagementResults.StoreFailedMessage);
        }
    }

    private async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> ApplyAsync(StoredBooking stored, BookingEditDto edit, string by, CancellationToken cancellationToken)
    {
        var errors = validator.ValidateEdit(edit, stored.Booking.Date);
        if (errors.Count > 0) {
            return ApiResults.Validation(errors);
        }

        var booking = stored.Booking;
        var edited = BookingRecords.Edited(booking, edit);
        if (booking.IsSameSubmissionAs(edited)) {
            return ApiResults.Ok(await dtos.CreateAsync(stored, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDto);
        }

        var now = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds());
        var after = edited with
        {
            History = [.. booking.History, new BookingHistoryRecord(BookingHistoryEvent.Edited, now) { By = by }],
            // A rejected or cancelled reservation is kept until three months after the decision, whatever its date says.
            ExpiresAt = BookingTransitions.IsFinalDecision(booking.Status) ? booking.ExpiresAt : BookingRetention.ExpiresAt(edited.Date),
        };
        var result = await changer.ChangeAsync(stored, webKeys.PrepareChange(booking, after), cancellationToken);
        if (ManagementResults.Problem(result) is { } failed) {
            return failed;
        }

        logger.LogInformation("Booking {BookingId} was edited", booking.Id);
        var current = await webKeys.TryProcessAsync(result.Stored!);
        return ApiResults.Ok(await dtos.CreateAsync(current, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDto);
    }
}
