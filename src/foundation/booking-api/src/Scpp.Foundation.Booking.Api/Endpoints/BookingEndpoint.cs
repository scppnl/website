using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Dayparts;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Logging;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.Validation;
using Scpp.Foundation.Booking.Api.Verification;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Endpoints;

internal sealed class BookingEndpoint(BookingRequestValidator validator, ILogger<BookingEndpoint> logger,
    TurnstileVerifier verifier, IBookingEmailSender emailSender, IBookingStore store, ISlotReader slots, TimeProvider clock)
{
    private const string VerificationFailedMessage = "Booking verification failed. Please try again.";
    private const string StoreFailedMessage = "Booking could not be stored. Please try again.";
    private const string InProgressMessage = "This booking is being processed. Please try again in a moment.";

    /// <summary>
    /// <c>POST /bookings</c>, in this order: validate (400), verify Turnstile (403, 503), check the slots (409
    /// <c>slot-unavailable</c>, 503), store (409 <c>submission-conflict</c>, 503), claim the mail, mail the rental team (503),
    /// mark the booking <c>teamNotified</c>, log the receipt. The answer is 201 with the booking's id. When the mail fails the
    /// claim is released and the booking stays stored with <c>teamNotified</c> false, and the form's retry (same
    /// <c>submissionId</c>, a new token) sends the mail again. A retry while another request holds the claim gets 503.
    /// </summary>
    internal async Task<Results<ApiResult<BookingCreatedDto>, ApiErrorResult>> PostAsync(
        BookingRequestDto request, CancellationToken cancellationToken)
    {
        var errors = validator.Validate(request);
        if (errors.Count > 0) {
            return ApiResults.Validation(errors);
        }

        if (await VerifyAsync(request, cancellationToken) is { } refused) {
            return refused;
        }

        if (await CheckSlotsAsync(request, cancellationToken) is { } taken) {
            return taken;
        }

        var (creation, problem) = await StoreAsync(BookingRecords.From(request, clock.GetUtcNow()), cancellationToken);
        if (problem is not null) {
            return problem;
        }

        // A retry of a booking whose mail was accepted needs no second mail.
        var booking = creation!.Stored.Booking;
        var announcement = booking.TeamNotified ? AnnouncementOutcome.Announced : await AnnounceAsync(request, creation.Stored, cancellationToken);
        if (announcement == AnnouncementOutcome.Announced) {
            return ApiResults.Created($"/bookings/{booking.Id}", new BookingCreatedDto { Id = booking.Id, Status = booking.Status },
                BookingJsonContext.Default.ApiResponseBookingCreatedDto);
        }

        return ApiResults.Unavailable(announcement switch
        {
            AnnouncementOutcome.InProgress => InProgressMessage,
            AnnouncementOutcome.StoreFailed => StoreFailedMessage,
            _ => "Booking email could not be sent. Please try again.",
        });
    }

    private async Task<ApiErrorResult?> VerifyAsync(BookingRequestDto request, CancellationToken cancellationToken)
    {
        var verification = await verifier.VerifyAsync(request.TurnstileToken!, cancellationToken);
        if (verification == VerificationOutcome.Accepted) {
            return null;
        }

        return verification == VerificationOutcome.Rejected
            ? ApiResults.VerificationFailed(VerificationFailedMessage)
            : ApiResults.Unavailable(VerificationFailedMessage);
    }

    /// <summary>
    /// Refuses a booking for a daypart that is held. Nothing is locked: a slot can still be taken after this, which is fine because
    /// a requested booking holds nothing and the approval is the real guard.
    /// </summary>
    private async Task<ApiErrorResult?> CheckSlotsAsync(BookingRequestDto request, CancellationToken cancellationToken)
    {
        try {
            var taken = await slots.TakenAsync(request.Date, request.Date, cancellationToken);
            var held = request.Dayparts!.Where(part => taken.Any(slot => slot.Daypart == part)).OrderBy(DaypartCatalog.OrderOf).ToArray();
            return held.Length == 0
                ? null
                : ApiResults.Error(StatusCodes.Status409Conflict, BookingErrorCodes.SlotUnavailable,
                    "One or more of the chosen dayparts are no longer available.", new Dictionary<string, string[]> { ["dayparts"] = held });
        } catch (FirestoreException exception) {
            logger.LogError(exception, "Booking slots could not be read: {FailureCategory}", exception.Category);
            return ApiResults.Unavailable(StoreFailedMessage);
        }
    }

    /// <summary>
    /// Stores the booking under its submission id. An id that is taken by the same booking is a retry; by another, a conflict.
    /// </summary>
    private async Task<(BookingCreation? Creation, ApiErrorResult? Problem)> StoreAsync(BookingRecord booking, CancellationToken cancellationToken)
    {
        try {
            var creation = await store.CreateAsync(booking, cancellationToken);
            return creation.IsNew || creation.Stored.Booking.IsSameSubmissionAs(booking)
                ? (creation, null)
                : (null, ApiResults.Error(StatusCodes.Status409Conflict, BookingErrorCodes.SubmissionConflict,
                    "This submission id was already used for a different booking."));
        } catch (FirestoreException exception) {
            logger.LogError(exception, "Booking could not be stored: {FailureCategory}", exception.Category);
            return (null, ApiResults.Unavailable(StoreFailedMessage));
        }
    }

    /// <summary>
    /// Mails the rental team once for a booking. The claim is taken before Gmail is called, and only one of two requests that
    /// read the same version of the booking gets it: the other is told to retry while the mail is being sent, so a slow Gmail
    /// call is never joined by a second one.
    /// </summary>
    private async Task<AnnouncementOutcome> AnnounceAsync(BookingRequestDto request, StoredBooking stored, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (stored.Booking.IsBeingAnnounced(now)) {
            return AnnouncementOutcome.InProgress;
        }

        StoredBooking? claimed;
        try {
            claimed = await store.ClaimNotificationAsync(stored, now, cancellationToken);
        } catch (FirestoreException exception) {
            logger.LogError(exception, "Booking {BookingId} could not be claimed for its mail: {FailureCategory}", stored.Booking.Id, exception.Category);
            return AnnouncementOutcome.StoreFailed;
        }

        return claimed is null ? AnnouncementOutcome.InProgress : await SendAsync(request, claimed, cancellationToken);
    }

    /// <summary>Sends the mail under the claim, then marks the booking and logs the receipt, or gives the claim up.</summary>
    private async Task<AnnouncementOutcome> SendAsync(BookingRequestDto request, StoredBooking claimed, CancellationToken cancellationToken)
    {
        var sent = false;
        try {
            sent = await emailSender.SendAsync(request, claimed.Booking.Id, cancellationToken);
        } finally {
            if (!sent) {
                await ReleaseClaimAsync(claimed);
            }
        }

        if (!sent) {
            return AnnouncementOutcome.MailFailed;
        }

        // The mail is out. Mark and log even if the visitor disconnects, or the next retry would mail again.
        await MarkTeamNotifiedAsync(claimed);
        logger.LogInformation("Booking request received: {BookingRequest}",
            JsonSerializer.Serialize(BookingReceipt.From(request), BookingJsonContext.Default.BookingReceipt));
        return AnnouncementOutcome.Announced;
    }

    private async Task ReleaseClaimAsync(StoredBooking claimed)
    {
        try {
            if (!await store.ReleaseNotificationAsync(claimed, CancellationToken.None)) {
                logger.LogWarning("Booking {BookingId} changed before its claim could be released", claimed.Booking.Id);
            }
        } catch (FirestoreException exception) {
            // The claim runs out by itself after its lease.
            logger.LogWarning(exception, "Booking {BookingId} could not release its claim: {FailureCategory}", claimed.Booking.Id, exception.Category);
        }
    }

    private async Task MarkTeamNotifiedAsync(StoredBooking stored)
    {
        try {
            if (!await store.MarkTeamNotifiedAsync(stored, CancellationToken.None)) {
                logger.LogWarning("Booking {BookingId} changed before it could be marked as announced", stored.Booking.Id);
            }
        } catch (FirestoreException exception) {
            // The mail was accepted, so the request succeeds. The claim stays until its lease runs out; a retry after that mails the rental team a second time.
            logger.LogWarning(exception, "Booking {BookingId} could not be marked as announced: {FailureCategory}", stored.Booking.Id, exception.Category);
        }
    }
}
