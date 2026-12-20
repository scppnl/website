using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>
/// The change is stored already, so a mail that fails is not an error of the request: <c>notified</c> stays false, and the same
/// change sent again mails again. A concurrent repeat can mail twice. The caller leaving does not cancel the mail, but the time of
/// the request does, so the answer still goes out: with too little time left before the reserve the mail is not tried, and a mail
/// that is cut off counts as not accepted. Once the mail is accepted, the answer says so whatever happens to the mark in the
/// history, so the page never offers to send an accepted mail again.
/// </summary>
internal sealed class StatusMailer(IRenterEmailSender mail, IBookingStore store, WebKeyDeadlines deadlines, ILogger<StatusMailer> logger)
{
    internal async Task<StoredBooking> SendAsync(StoredBooking stored)
    {
        var latest = stored.Booking.History[^1];
        if (deadlines.UntilMailEnd < deadlines.MailMinimum) {
            logger.LogWarning("Booking {BookingId} is not mailed: too little time is left in the request", stored.Booking.Id);
            return stored;
        }

        if (!await TrySendAsync(stored, latest)) {
            return stored;
        }

        return await RecordAcceptedAsync(stored, latest) ?? Accepted(stored, latest);
    }

    private async Task<bool> TrySendAsync(StoredBooking stored, BookingHistoryRecord latest)
    {
        using var bound = new CancellationTokenSource(deadlines.UntilMailEnd);
        string category;
        try {
            return await mail.SendAsync(new(stored.Booking, latest.Event, latest.Comment ?? ""), bound.Token).WaitAsync(bound.Token);
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            // The mail may or may not have gone out, and the exception can carry the address: log its type only.
            category = exception is OperationCanceledException ? "timeout" : exception.GetType().Name;
        }

        logger.LogWarning("Booking {BookingId} could not be mailed ({FailureCategory})", stored.Booking.Id, category);
        return false;
    }

    /// <summary>Null when it could not be recorded: the caller still has an accepted mail to report.</summary>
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
        using var bound = new CancellationTokenSource(deadlines.ForFinalization);
        try {
            return await store.SetHistoryAsync(stored, Accepted(stored, latest).Booking.History, bound.Token);
        } catch (Exception exception) when (exception is FirestoreException or OperationCanceledException) {
            // The mail is out. Say so in the log; the answer still reports it as accepted.
            logger.LogWarning(exception, "Booking {BookingId} could not record that its renter was mailed", stored.Booking.Id);
            return null;
        }
    }

    private async Task<StoredBooking?> TryReadAsync(string id)
    {
        using var bound = new CancellationTokenSource(deadlines.ForFinalization);
        try {
            return await store.GetAsync(id, bound.Token);
        } catch (Exception exception) when (exception is FirestoreException or OperationCanceledException) {
            logger.LogWarning(exception, "Booking {BookingId} could not be read again to record that its renter was mailed", id);
            return null;
        }
    }

    private static StoredBooking Accepted(StoredBooking stored, BookingHistoryRecord latest)
    {
        var history = stored.Booking.History.ToArray();
        history[stored.Booking.History.ToList().LastIndexOf(latest)] = latest with { Notified = true };
        return stored with { Booking = stored.Booking with { History = history } };
    }
}
