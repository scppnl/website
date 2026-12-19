using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Shared.Api.Authentication;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>
/// The status of one reservation. Managers only. The manager recorded with a change is the signed-in user, never something from the
/// body. Every change names, in <c>If-Match</c>, the version of the reservation the manager saw.
/// </summary>
internal sealed class BookingStatusEndpoint(BookingLoader loader, BookingChanger changer, IRenterEmailSender mail, IBookingStore store,
    BookingDtoFactory dtos, TimeProvider clock, WebKeyWorkflow webKeys, ILogger<BookingStatusEndpoint> logger)
{
    internal const int MaxCommentLength = 1000;

    /// <summary>
    /// <c>PUT /bookings/{id}/status</c>: moves the reservation to the status in the body. Forward moves are the usual ones
    /// (requested to approved, rejected or cancelled; approved to completed or cancelled; completed to cancelled); a move back is
    /// allowed only to the status the latest change came from, as an undo, and not after an edit. Approving, completing or undoing
    /// into one of those takes the dayparts: 409 <c>slot-taken</c> when another reservation holds one. 409
    /// <c>transition-not-allowed</c> for any other move. 200 with the reservation and its new revision; 400, 404, 412 or 428;
    /// 503 when the store or the mail service cannot be used. Repeating the change that was just made changes nothing, which with
    /// <c>notify</c> mails the renter if that mail has not been accepted yet. With <c>notify</c>, the renter is mailed once about a
    /// stored change; a mail that fails leaves the change stored with <c>notified</c> false.
    /// </summary>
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

    /// <summary>The change a manager asks for: the status it goes to, whether it takes the latest change back, and what to record.</summary>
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
        var notify = change.Notify && !(webKeys.Enabled && webKeys.NeedsKey(booking with { Status = change.Target }));
        var after = webKeys.PrepareChange(booking, Next(booking, change with { Notify = notify }));
        var result = await changer.ChangeAsync(stored, after, cancellationToken);
        if (ManagementResults.Problem(result) is { } failed) {
            return failed;
        }

        logger.LogInformation("Booking {BookingId} is {Status}", booking.Id, change.Target);
        var current = await webKeys.TryProcessAsync(result.Stored!);
        return await FinishAsync(current, notify, cancellationToken);
    }

    /// <summary>The same status again: nothing changes when it is the change that was just made, and anything else is not a move.</summary>
    private async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> RepeatAsync(
        StoredBooking stored, BookingStatus target, string comment, bool notify, CancellationToken cancellationToken)
    {
        // Only the change that is the last thing that happened to the reservation: after an edit (which can have given it another
        // renter) the comment and the mail of that change are no longer to be sent, and a repeat of it is not a move.
        var latest = stored.Booking.History.LastOrDefault();
        if (latest is not { IsStatusChange: true, To: { } to } || to != target || (latest.Comment ?? "") != comment) {
            return ManagementResults.TransitionNotAllowed(stored.Booking.Status, target);
        }

        var usesKeyEmail = stored.Booking.WebKey?.DesiredReference is not null ||
            webKeys.Enabled && webKeys.NeedsKey(stored.Booking);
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

    /// <summary>
    /// Rejected and cancelled reservations are kept three months after the decision; a reservation that comes back from one of them
    /// is kept until three months after its date again. Any other move keeps what it had.
    /// </summary>
    private static DateTimeOffset ExpiryAfter(BookingRecord booking, BookingStatus target, DateTimeOffset now)
    {
        if (BookingTransitions.IsFinalDecision(target)) {
            return BookingRetention.ExpiresAt(VenueTime.DayOf(now));
        }

        return BookingTransitions.IsFinalDecision(booking.Status) ? BookingRetention.ExpiresAt(booking.Date) : booking.ExpiresAt;
    }

    /// <summary>The mail to the renter, when it is asked for, then the answer: the reservation as stored.</summary>
    private async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> FinishAsync(StoredBooking stored, bool notify, CancellationToken cancellationToken)
    {
        var current = notify ? await NotifyAsync(stored) : stored;
        return ApiResults.Ok(await dtos.CreateAsync(current, cancellationToken), BookingJsonContext.Default.ApiResponseBookingDto);
    }

    /// <summary>
    /// One attempt. The change is stored already, so a mail that fails is not an error of the request: <c>notified</c> stays false,
    /// and the same change sent again mails again. A concurrent repeat can mail twice. Neither the mail nor the mark of its
    /// acceptance is cancelled by the caller leaving. Once the mail is accepted, the answer says so whatever happens to the mark
    /// in the history, so the page never offers to send an accepted mail again.
    /// </summary>
    private async Task<StoredBooking> NotifyAsync(StoredBooking stored)
    {
        var latest = stored.Booking.History[^1];
        if (!await mail.SendAsync(new(stored.Booking, latest.Event, latest.Comment ?? ""), CancellationToken.None)) {
            return stored;
        }

        return await RecordAcceptedAsync(stored, latest) ?? Accepted(stored, latest);
    }

    /// <summary>
    /// Records in the history that the mail was accepted, with one more try on a fresh read when the first write failed or the
    /// version had moved. Null when it could not be recorded: the caller still has an accepted mail to report.
    /// </summary>
    private async Task<StoredBooking?> RecordAcceptedAsync(StoredBooking stored, BookingHistoryRecord latest)
    {
        if (await TryRecordAsync(stored, latest) is { } written) {
            return written;
        }

        var fresh = await TryReadAsync(stored.Booking.Id);
        // Someone changed the reservation: what is stored now is the truth, and this change is not the latest any more.
        return fresh is null || !fresh.Booking.History.Contains(latest) ? fresh : await TryRecordAsync(fresh, latest);
    }

    private async Task<StoredBooking?> TryRecordAsync(StoredBooking stored, BookingHistoryRecord latest)
    {
        try {
            return await store.SetHistoryAsync(stored, Accepted(stored, latest).Booking.History, CancellationToken.None);
        } catch (FirestoreException exception) {
            // The mail is out. Say so in the log; the answer still reports it as accepted.
            logger.LogWarning(exception, "Booking {BookingId} could not record that its renter was mailed: {FailureCategory}", stored.Booking.Id, exception.Category);
            return null;
        }
    }

    private async Task<StoredBooking?> TryReadAsync(string id)
    {
        try {
            return await store.GetAsync(id, CancellationToken.None);
        } catch (FirestoreException exception) {
            logger.LogWarning(exception, "Booking {BookingId} could not be read again to record that its renter was mailed: {FailureCategory}", id, exception.Category);
            return null;
        }
    }

    /// <summary>The booking with the mail marked as accepted on its latest change, as stored or only in the answer.</summary>
    private static StoredBooking Accepted(StoredBooking stored, BookingHistoryRecord latest)
    {
        var history = stored.Booking.History.ToArray();
        history[stored.Booking.History.ToList().LastIndexOf(latest)] = latest with { Notified = true };
        return stored with { Booking = stored.Booking with { History = history } };
    }
}
