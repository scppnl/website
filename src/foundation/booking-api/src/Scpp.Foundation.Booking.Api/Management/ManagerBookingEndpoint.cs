using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.Validation;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Authentication;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Management;

internal sealed class ManagerBookingEndpoint(BookingChanger changer, IBookingStore store, BookingRequestValidator validator, BookingDtoFactory dtos, TimeProvider clock,
    WebKeyWorkflow webKeys, ILogger<ManagerBookingEndpoint> logger)
{
    /// <summary>The optional <c>submissionId</c> is the id of the reservation, so sending the same request again, for example after an answer was lost, stores nothing twice and answers with the reservation that is there.</summary>
    internal async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> AddAsync(BookingRequestDto request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var errors = validator.ValidateAdded(request);
        if (errors.Count > 0) {
            return ApiResults.Validation(errors);
        }

        var id = request.SubmissionId ?? Guid.NewGuid().ToString("D");
        var booking = BookingRecords.Added(request, id, request.Status ?? BookingStatus.Requested, user.EmailAddress() ?? "", clock.GetUtcNow());
        if (webKeys.Enabled && webKeys.NeedsKey(booking)) {
            // An approved reservation has its key from the start, so a manager can preview it, like one that was approved later.
            booking = webKeys.Schedule(booking);
        }

        try {
            var existing = request.SubmissionId is null ? null : await store.GetAsync(id, cancellationToken);
            var result = existing is not null ? BookingChangeResult.AlreadyExists(existing) : await changer.ChangeAsync(null, booking, cancellationToken);
            return await AnswerAsync(result, booking, cancellationToken);
        } catch (FirestoreException exception) {
            logger.LogError(exception, "A booking could not be added: {FailureCategory}", exception.Category);
            return ApiResults.Unavailable(ManagementResults.StoreFailedMessage);
        }
    }

    private async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> AnswerAsync(
        BookingChangeResult result, BookingRecord booking, CancellationToken cancellationToken)
    {
        if (result.Outcome == BookingChangeOutcome.AlreadyExists) {
            // The same request again stores nothing: the reservation that is there is the answer. Anything else with this id is another one.
            return IsRetryOf(result.Stored!.Booking, booking)
                ? ApiResults.Created($"/bookings/{booking.Id}", await dtos.CreateAsync(result.Stored, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDto)
                : ManagementResults.SubmissionConflict();
        }

        if (ManagementResults.Problem(result) is { } failed) {
            return failed;
        }

        logger.LogInformation("Booking {BookingId} was added as {Status}", booking.Id, booking.Status);
        // Only a reservation this request stored issues its key: a retry that finds it there (above) must not make a second one.
        var stored = booking.WebKey is null ? result.Stored! : await webKeys.TryProcessAsync(result.Stored!, null);
        return ApiResults.Created($"/bookings/{booking.Id}", await dtos.CreateAsync(stored, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDto);
    }

    /// <summary>Its status and history may have moved on since, which does not make the retry another booking.</summary>
    private static bool IsRetryOf(BookingRecord existing, BookingRecord added) =>
        existing.Source == BookingSource.Manager && existing.IsSameSubmissionAs(added) &&
        existing.History.FirstOrDefault() is { Event: BookingHistoryEvent.Added, By: var by } && by == added.History[0].By;
}
