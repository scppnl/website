using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Management;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed class BookingWebKeyEndpoint(BookingLoader loader, WebKeyWorkflow webKeys, BookingDtoFactory dtos, ILogger<BookingWebKeyEndpoint> logger)
{
    internal async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> PutAsync(
        string id, string? ifMatch, WebKeyAction action, CancellationToken cancellationToken)
    {
        try {
            var (stored, problem) = await loader.LoadAsync(id, ifMatch, cancellationToken);
            if (problem is not null) {
                return problem;
            }

            return await ApplyAsync(stored!, action, cancellationToken);
        } catch (FirestoreException exception) {
            logger.LogWarning(exception, "WebKey update for reservation {BookingId} could not be stored ({FailureCategory})", id, exception.Category);
            return ApiResults.Unavailable(ManagementResults.StoreFailedMessage);
        }
    }

    private async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> ApplyAsync(
        StoredBooking stored, WebKeyAction action, CancellationToken cancellationToken)
    {
        var booking = stored.Booking;
        var canIssue = webKeys.Enabled && webKeys.NeedsKey(booking);
        if (action == WebKeyAction.Email && (!canIssue || booking.Status != BookingStatus.Completed || booking.WebKey?.Status != "ready") ||
            booking.WebKey is null && !canIssue) {
            return ApiResults.Error(StatusCodes.Status409Conflict, "web-key-not-available", "This reservation cannot issue or email a WebKey.");
        }

        var update = PrepareUpdate(booking, action);
        var scheduled = update is null ? stored : await webKeys.SaveAsync(stored, update, cancellationToken);
        if (scheduled is null) {
            return ManagementResults.Stale();
        }

        var updated = await webKeys.ProcessAsync(scheduled);
        return ApiResults.Ok(await dtos.CreateAsync(updated, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDto);
    }

    private WebKeyRecord? PrepareUpdate(BookingRecord booking, WebKeyAction action)
    {
        var key = booking.WebKey;
        if (action == WebKeyAction.Email && key is not null) {
            return key with { EmailStatus = "pending" };
        }

        if (!webKeys.Enabled || !webKeys.NeedsKey(booking)) {
            return null;
        }

        // A key that has one is processed as it is: a failed one is tried again, a revocation that failed is revoked again.
        return key?.DesiredReference is null ? webKeys.Schedule(booking).WebKey : null;
    }
}
