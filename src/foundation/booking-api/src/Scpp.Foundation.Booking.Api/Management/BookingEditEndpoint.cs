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

internal sealed class BookingEditEndpoint(BookingLoader loader, BookingChanger changer, BookingRequestValidator validator, BookingDtoFactory dtos, TimeProvider clock, WebKeyWorkflow webKeys,
    ILogger<BookingEditEndpoint> logger)
{
    /// <summary>The history records that it was edited, and by whom, without the values.</summary>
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
        var current = await webKeys.TryProcessAsync(result.Stored!, booking.WebKey);
        return ApiResults.Ok(await dtos.CreateAsync(current, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDto);
    }
}
