using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Shared.Api.Authentication;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>The manager recorded with a change is the signed-in user, never something from the body.</summary>
internal sealed class BookingStatusEndpoint(BookingLoader loader, BookingChanger changer, StatusMailer mailer,
    BookingDtoFactory dtos, TimeProvider clock, WebKeyWorkflow webKeys, ILogger<BookingStatusEndpoint> logger)
{
    internal const int MaxCommentLength = 1000;

    internal async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> PutAsync(
        string id, BookingStatusUpdateDto update, string? ifMatch, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Validate(update) is { } invalid) {
            return invalid;
        }

        try {
            var (stored, problem) = await loader.LoadAsync(id, ifMatch, cancellationToken);
            return problem is not null ? problem : await ApplyAsync(stored!, update, user.EmailAddress() ?? "", cancellationToken);
        } catch (FirestoreException exception) {
            logger.LogError(exception, "Booking {BookingId} could not be changed: {FailureCategory}", id, exception.Category);
            return ApiResults.Unavailable(ManagementResults.StoreFailedMessage);
        }
    }

    private sealed record StatusChange(BookingStatus Target, bool Undo, string Comment, string By, bool Notify);

    private static ApiErrorResult? Validate(BookingStatusUpdateDto update)
    {
        var errors = new Dictionary<string, string[]>();
        if (update.Status is null) {
            errors["status"] = ["Choose requested, approved, completed, rejected or cancelled."];
        }

        if ((update.Comment?.Trim().Length ?? 0) > MaxCommentLength) {
            errors["comment"] = [$"Keep the comment to {MaxCommentLength} characters."];
        }

        return errors.Count > 0 ? ApiResults.Validation(errors) : null;
    }

    private async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> ApplyAsync(
        StoredBooking stored, BookingStatusUpdateDto update, string by, CancellationToken cancellationToken)
    {
        var booking = stored.Booking;
        var target = update.Status!.Value;
        var comment = update.Comment?.Trim() ?? "";
        if (target == booking.Status) {
            return await RepeatAsync(stored, target, comment, update.Notify, cancellationToken);
        }

        var undo = BookingTransitions.IsUndo(booking, target);
        if (!undo && !BookingTransitions.IsForward(booking.Status, target)) {
            return ManagementResults.TransitionNotAllowed(booking.Status, target);
        }

        return await CommitTransitionAsync(stored, new(target, undo, comment, by, update.Notify), cancellationToken);
    }

    private async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> CommitTransitionAsync(
        StoredBooking stored, StatusChange change, CancellationToken cancellationToken)
    {
        var booking = stored.Booking;
        // The key mail takes the place of the completion mail. Approving mails as usual: the key is only made then, and sent on completion.
        var notify = change.Notify && !(change.Target == BookingStatus.Completed && webKeys.Enabled && webKeys.NeedsKey(booking with { Status = change.Target }));
        var after = webKeys.PrepareChange(booking, Next(booking, change with { Notify = notify }));
        var result = await changer.ChangeAsync(stored, after, cancellationToken);
        if (ManagementResults.Problem(result) is { } failed) {
            return failed;
        }

        logger.LogInformation("Booking {BookingId} is {Status}", booking.Id, change.Target);
        var current = await webKeys.TryProcessAsync(result.Stored!, booking.WebKey, change.Target);
        return await FinishAsync(current, notify, cancellationToken);
    }

    private async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> RepeatAsync(
        StoredBooking stored, BookingStatus target, string comment, bool notify, CancellationToken cancellationToken)
    {
        // Only the change that is the last thing that happened to the reservation: after an edit (which can have given it another
        // renter) the comment and the mail of that change are no longer to be sent, and a repeat of it is not a move.
        var latest = stored.Booking.History.LastOrDefault();
        if (latest is not { IsStatusChange: true, To: { } to } || to != target || (latest.Comment ?? "") != comment) {
            return ManagementResults.TransitionNotAllowed(stored.Booking.Status, target);
        }

        // The move records a failed ordinary mail (Notified is false) only when it tried that one: then that mail is the one to
        // retry, whatever the key is now (WebKeys can have been switched off since the approval made one).
        var usesKeyEmail = target == BookingStatus.Completed && latest.Notified != false &&
            (stored.Booking.WebKey?.DesiredReference is not null || webKeys.Enabled && webKeys.NeedsKey(stored.Booking));
        return await FinishAsync(stored, !usesKeyEmail && notify && latest.Notified != true, cancellationToken);
    }

    private BookingRecord Next(BookingRecord booking, StatusChange change)
    {
        var (target, undo, comment, by, notify) = change;
        var now = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds());
        var entry = new BookingHistoryRecord(undo ? BookingHistoryEvent.Undone : BookingHistoryEvent.StatusChanged, now)
        {
            By = by, From = booking.Status, To = target, Comment = comment.Length > 0 ? comment : null, Notified = notify ? false : null,
        };
        return booking with { Status = target, History = [.. booking.History, entry], ExpiresAt = ExpiryAfter(booking, target, now) };
    }

    private static DateTimeOffset ExpiryAfter(BookingRecord booking, BookingStatus target, DateTimeOffset now)
    {
        if (BookingTransitions.IsFinalDecision(target)) {
            return BookingRetention.ExpiresAt(VenueTime.DayOf(now));
        }

        return BookingTransitions.IsFinalDecision(booking.Status) ? BookingRetention.ExpiresAt(booking.Date) : booking.ExpiresAt;
    }

    private async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> FinishAsync(StoredBooking stored, bool notify, CancellationToken cancellationToken)
    {
        var current = notify ? await mailer.SendAsync(stored) : stored;
        return ApiResults.Ok(await dtos.CreateAsync(current, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDto);
    }
}
