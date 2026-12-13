using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.Validation;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Authentication;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>A reservation a manager adds by hand: a phone call or an e-mail that did not come through the form.</summary>
internal sealed class ManagerBookingEndpoint(BookingChanger changer, IBookingStore store, BookingRequestValidator validator, BookingDtoFactory dtos, TimeProvider clock,
    ILogger<ManagerBookingEndpoint> logger)
{
    /// <summary>
    /// <c>POST /bookings</c> with a manager's token: the same details as the form, without a security token, and optionally a
    /// <c>status</c> of <c>requested</c> (the default) or <c>approved</c>. The reservation gets <c>manager</c> as its source, and no mail
    /// goes to the rental team or the renter. Approved takes the dayparts: 409 <c>slot-taken</c> when another reservation holds one.
    /// The optional <c>submissionId</c> (a lowercase UUID) is the id of the reservation, so sending the same request again, for
    /// example after an answer was lost, stores nothing twice and answers with the reservation that is there; the same id with other
    /// details is 409 <c>submission-conflict</c>. Without one the reservation gets a new id. 201 with the reservation; 400 or 503.
    /// </summary>
    internal async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> AddAsync(BookingRequestDto request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var errors = validator.ValidateAdded(request);
        if (errors.Count > 0) {
            return ApiResults.Validation(errors);
        }

        var id = request.SubmissionId ?? Guid.NewGuid().ToString("D");
        var booking = BookingRecords.Added(request, id, request.Status ?? BookingStatus.Requested, user.EmailAddress() ?? "", clock.GetUtcNow());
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
        return ApiResults.Created($"/bookings/{booking.Id}", await dtos.CreateAsync(result.Stored!, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDto);
    }

    /// <summary>
    /// Whether the booking that is there came from this very request: added by hand with the same details. Its status and history
    /// may have moved on since, which does not make the retry another booking.
    /// </summary>
    private static bool IsRetryOf(BookingRecord existing, BookingRecord added) =>
        existing.Source == BookingSource.Manager && existing.IsSameSubmissionAs(added) &&
        existing.History.FirstOrDefault() is { Event: BookingHistoryEvent.Added, By: var by } && by == added.History[0].By;
}
