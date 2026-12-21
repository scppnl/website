using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Management;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>Nothing is retried later: any failure, running out of time included, is left to a manager.</summary>
internal sealed class WebKeyWorkflow(
    IBookingStore store,
    IWebKeyProtection protection,
    WebKeyAvailability availability,
    IRenterEmailSender mail,
    TimeProvider clock,
    WebKeyDeadlines deadlines,
    WebKeySuffixes suffixes,
    ILogger<WebKeyWorkflow> logger)
{
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    private readonly IBookingWebKeyProvider? provider = availability.Provider;

    internal bool Enabled => availability.Enabled;

    internal bool IsClaimed(BookingRecord booking) => booking.WebKey?.ClaimUntil > clock.GetUtcNow();

    /// <summary>
    /// All work happens inside a request that holds the claim, so a key still issuing, revoking or sending without one belongs to a
    /// request that died. Showing it as failed puts the manager's buttons back. A revocation that is still outstanding is shown
    /// as such, whatever the replacement key is doing.
    /// </summary>
    internal (string Status, string EmailStatus) Shown(BookingRecord booking)
    {
        var key = booking.WebKey!;
        if (IsClaimed(booking)) {
            return (key.Status, key.EmailStatus);
        }

        var status = NeedsRevocation(key)
            ? "revocation-failed"
            : key.Status switch { "pending" => "failed", "revoking" => "revocation-failed", _ => key.Status };
        return (status, key.EmailStatus == "sending" ? "review" : key.EmailStatus);
    }

    internal static bool NeedsRevocation(WebKeyRecord key) =>
        key.ProviderReference is not null && key.ProviderReference != key.DesiredReference;

    /// <summary>The key is made when the reservation is approved, so a manager can preview it, and mailed when it is completed.</summary>
    internal bool NeedsKey(BookingRecord booking) => BookingTransitions.Holds(booking.Status) &&
        WebKeyAccess.Doors(booking.Building).Count > 0 && HasTimeLeft(booking);

    internal BookingRecord PrepareChange(BookingRecord before, BookingRecord after)
    {
        var hadKey = before.WebKey?.DesiredReference is not null;
        var moved = before.Status != after.Status;
        if (Enabled && NeedsKey(after) && (moved && !hadKey || hadKey && WebKeyAccess.Changed(before, after))) {
            return Schedule(after);
        }

        // The key was made when the reservation was approved: completing it is what sends the link.
        if (Enabled && NeedsKey(after) && moved && after.Status == BookingStatus.Completed && after.WebKey is { DesiredReference: not null } existing) {
            return after with { WebKey = existing with { EmailStatus = "pending" } };
        }

        // With WebKeys off nothing can revoke the old key, but it must not stay usable for access that changed.
        if (after.WebKey is { DesiredReference: not null } key && (!NeedsKey(after) || !Enabled && WebKeyAccess.Changed(before, after))) {
            return after with
            {
                WebKey = key with
                {
                    DesiredReference = null,
                    EncryptedUrl = null,
                    Periods = null,
                    Status = key.ProviderReference is null ? "revoked" : "revoking",
                    EmailStatus = "none",
                    ClaimUntil = null,
                },
            };
        }

        return after;
    }

    internal BookingRecord Schedule(BookingRecord booking) => booking with
    {
        WebKey = new WebKeyRecord
        {
            DesiredReference = NewReference(booking),
            ProviderReference = booking.WebKey?.ProviderReference,
            ProviderShareId = booking.WebKey?.ProviderShareId,
            ProviderUserId = booking.WebKey?.ProviderUserId,
            Periods = WebKeyAccess.Periods(booking).Where(period => period.End > clock.GetUtcNow()).ToArray(),
            EmailStatus = booking.Status == BookingStatus.Completed ? "pending" : "none",
        },
    };

    /// <summary>
    /// A replacement must differ from the reference that is active at the provider: if it repeated it, nothing would be revoked
    /// and the old link would stay usable. The reference that was wanted before is avoided too, so every schedule has its own.
    /// </summary>
    private string NewReference(BookingRecord booking)
    {
        string reference;
        do {
            reference = WebKeyReference.New(booking.Id, suffixes.Next());
        } while (reference == booking.WebKey?.ProviderReference || reference == booking.WebKey?.DesiredReference);

        return reference;
    }

    /// <summary>
    /// Only what the change just scheduled, which is a key that differs from <paramref name="before"/>: new work, a failed key that is
    /// completed (which is tried again before it is mailed), or a mail that completing made due. Abandoned work waits for a
    /// manager, so an edit of something else does not try it again. Completing the reservation is always a request for the
    /// key and its mail, so when <paramref name="movedTo"/> is completed pending or failed work is processed even when the key looks the
    /// same as before (a failed or unsent key that was left there when a completion was undone).
    /// </summary>
    internal async Task<StoredBooking> TryProcessAsync(StoredBooking stored, WebKeyRecord? before, BookingStatus? movedTo = null)
    {
        if (movedTo != BookingStatus.Completed && stored.Booking.WebKey == before || stored.Booking.WebKey is not { } key ||
            key is not { Status: "pending" or "revoking" or "failed" } && key.EmailStatus != "pending" || IsClaimed(stored.Booking)) {
            return stored;
        }

        try {
            return await ProcessAsync(stored);
        } catch (FirestoreException exception) {
            logger.LogWarning(exception, "WebKey processing for reservation {BookingId} could not be stored ({FailureCategory})",
                stored.Booking.Id, exception.Category);
            return stored;
        }
    }

    internal async Task<StoredBooking> ProcessAsync(StoredBooking stored)
    {
        if (!Enabled || stored.Booking.WebKey is not { } key || IsClaimed(stored.Booking)) {
            return stored;
        }

        if (NeedsRevocation(key)) {
            stored = await RevokeAsync(stored, key);
            key = stored.Booking.WebKey!;
            if (NeedsRevocation(key)) {
                return stored;
            }
        }

        if (IsClaimed(stored.Booking) || key.DesiredReference is null || !NeedsKey(stored.Booking)) {
            return stored;
        }

        if (key.Status is "pending" or "failed") {
            stored = await IssueAsync(stored, key);
            key = stored.Booking.WebKey!;
        }

        // The key can be previewed while the reservation is approved, but only a completed reservation sends it.
        return !IsClaimed(stored.Booking) && stored.Booking.Status == BookingStatus.Completed && key.Status == "ready" && key.EmailStatus is ("pending" or "sending")
            ? await SendAsync(stored, key)
            : stored;
    }

    internal async Task<string?> ReadyUrlAsync(BookingRecord booking, CancellationToken cancellationToken)
    {
        if (!NeedsKey(booking) || booking.WebKey is not
            { Status: "ready", DesiredReference: { } reference, EncryptedUrl: { } ciphertext } key ||
            key.ProviderReference != reference) {
            return null;
        }

        var url = await protection.DecryptAsync(reference, ciphertext, cancellationToken);
        return ValidUrl(url) ? url : null;
    }

    internal bool HasTimeLeft(BookingRecord booking) => WebKeyAccess.Periods(booking).Any(period => period.End > clock.GetUtcNow());

    private async Task<StoredBooking> RevokeAsync(StoredBooking stored, WebKeyRecord key)
    {
        var claimed = await SaveBoundedAsync(stored, key with { Status = "revoking", ClaimUntil = clock.GetUtcNow() + Lease });
        if (claimed is null) {
            return await CurrentAsync(stored);
        }

        if (!await RemoteAsync(token => provider!.RevokeAsync(key.ProviderReference!, stored.Booking.Id, key.ProviderShareId, key.ProviderUserId, token))) {
            return await FailureAsync(claimed, "revocation-failed");
        }

        return await SaveBoundedAsync(claimed, key with
        {
            ProviderReference = null, ProviderShareId = null, ProviderUserId = null, EncryptedUrl = null, ClaimUntil = null,
            Status = key.DesiredReference is null ? "revoked" : "pending",
        }) ?? await CurrentAsync(claimed);
    }

    private async Task<StoredBooking> IssueAsync(StoredBooking stored, WebKeyRecord key)
    {
        var reference = key.DesiredReference!;
        var claimed = await SaveBoundedAsync(stored, key with { ProviderReference = reference, ClaimUntil = clock.GetUtcNow() + Lease });
        if (claimed is null) {
            return await CurrentAsync(stored);
        }

        var periods = key.Periods ?? [];
        if (!periods.Any(period => period.End > clock.GetUtcNow())) {
            return await FailureAsync(claimed, "expired");
        }

        return await MakeShareAsync(claimed, key, periods);
    }

    /// <summary>Two steps, with the receiver saved in between: a share whose answer is lost has no id, and is then found through its receiver.</summary>
    private async Task<StoredBooking> MakeShareAsync(StoredBooking claimed, WebKeyRecord key, IReadOnlyList<WebKeyPeriod> periods)
    {
        var booking = claimed.Booking;
        var reference = key.DesiredReference!;
        var request = new WebKeyRequest(reference, WebKeyAccess.Doors(booking.Building), periods, booking.Renter.Name, booking.Id);
        if (await RemoteAsync(token => provider!.EnsureReceiverAsync(request, key.ProviderUserId, token)) is not { } receiverId) {
            return await FailureAsync(claimed, "failed");
        }

        var saved = receiverId == key.ProviderUserId
            ? claimed
            : await SaveBoundedAsync(claimed, booking.WebKey! with { ProviderUserId = receiverId });
        if (saved is null) {
            return await CurrentAsync(claimed);
        }

        var result = await RemoteAsync(token => provider!.IssueAsync(request, receiverId, token));
        // The share can exist without a usable link: keep its id, so that revoking does not depend on finding it again.
        var withShare = saved.Booking.WebKey! with { ProviderShareId = result?.ShareId ?? key.ProviderShareId };
        if (ValidUrl(result?.Url) &&
            await RemoteAsync(token => protection.EncryptAsync(reference, result!.Url!, token)) is { } cipher) {
            return await SaveBoundedAsync(saved, withShare with { EncryptedUrl = cipher, Status = "ready", ClaimUntil = null })
                ?? await CurrentAsync(saved);
        }

        return await FailureAsync(saved, "failed", withShare);
    }

    private async Task<StoredBooking> SendAsync(StoredBooking stored, WebKeyRecord key)
    {
        // A request that died after Gmail accepted the message leaves a sending state. Require manager review.
        if (key.EmailStatus == "sending") {
            return await SaveBoundedAsync(stored, key with { EmailStatus = "review", ClaimUntil = null })
                ?? await CurrentAsync(stored);
        }

        // The mail must be done early enough to save the outcome and answer: with too little time it stays pending, and the page offers to send it.
        if (deadlines.UntilMailEnd < deadlines.MailMinimum) {
            logger.LogWarning("WebKey mail for reservation {BookingId} is left pending: too little time is left in the request", stored.Booking.Id);
            return stored;
        }

        var claimed = await SaveBoundedAsync(stored, key with { EmailStatus = "sending", ClaimUntil = clock.GetUtcNow() + Lease });
        if (claimed is null) {
            return await CurrentAsync(stored);
        }

        var outcome = await DeliverAsync(claimed.Booking, key);
        return await RecordDeliveryAsync(claimed, key, outcome);
    }

    private async Task<string> DeliverAsync(BookingRecord booking, WebKeyRecord key)
    {
        using var deadline = new CancellationTokenSource(deadlines.UntilMailEnd);
        string category;
        try {
            if (await ReadyUrlAsync(booking, deadline.Token) is not { } url) {
                return "review";
            }

            var latest = booking.History.LastOrDefault();
            var comment = latest?.To == BookingStatus.Completed ? latest.Comment ?? "" : "";
            var accepted = await mail.SendAsync(new(booking, BookingHistoryEvent.StatusChanged, comment)
            {
                WebKeyUrl = url,
                WebKeyPeriods = key.Periods ?? WebKeyAccess.Periods(booking),
            }, deadline.Token).WaitAsync(deadline.Token);
            return accepted ? "sent" : "review";
        } catch (Exception exception) when (exception is not FirestoreException) {
            // The mail may or may not have gone out: a manager decides. The exception can carry the URL, so log its type only.
            category = exception.GetType().Name;
        }

        logger.LogWarning("WebKey mail for reservation {BookingId} could not be completed ({FailureCategory})", booking.Id, category);
        return "review";
    }

    private async Task<StoredBooking> RecordDeliveryAsync(StoredBooking claimed, WebKeyRecord key, string outcome)
    {
        var booking = claimed.Booking;
        if (outcome != "sent") {
            logger.LogWarning("WebKey mail for reservation {BookingId} is {DeliveryStatus}", booking.Id, outcome);
        }

        var history = booking.History;
        if (outcome == "sent" && history.LastOrDefault()?.To == BookingStatus.Completed) {
            history = [.. history.Take(history.Count - 1), history[^1] with { Notified = true }];
        }

        var updated = booking with
        {
            History = history,
            WebKey = key with { EmailStatus = outcome, ClaimUntil = null },
        };
        return await CommitBoundedAsync(claimed, updated) ?? await CurrentAsync(claimed);
    }

    private async Task<StoredBooking> FailureAsync(StoredBooking stored, string status, WebKeyRecord? key = null)
    {
        logger.LogWarning("WebKey processing for reservation {BookingId} is {KeyStatus}", stored.Booking.Id, status);
        return await SaveBoundedAsync(stored, (key ?? stored.Booking.WebKey!) with { Status = status, ClaimUntil = null })
            ?? await CurrentAsync(stored);
    }

    internal Task<StoredBooking?> SaveAsync(StoredBooking stored, WebKeyRecord key, CancellationToken cancellationToken) =>
        store.CommitAsync(new(stored, stored.Booking with { WebKey = key }, []), cancellationToken);

    private Task<StoredBooking?> SaveBoundedAsync(StoredBooking stored, WebKeyRecord key) =>
        CommitBoundedAsync(stored, stored.Booking with { WebKey = key });

    /// <summary>
    /// Runs out of time before the request does, so that the answer is still sent. A write that is cut off is reported like one
    /// that lost to another change (null): the caller reads what is stored, or keeps what it has. The expired claim then shows the state.
    /// </summary>
    private async Task<StoredBooking?> CommitBoundedAsync(StoredBooking stored, BookingRecord updated)
    {
        using var bound = new CancellationTokenSource(deadlines.ForFinalization);
        try {
            return await store.CommitAsync(new(stored, updated, []), bound.Token);
        } catch (OperationCanceledException exception) {
            logger.LogWarning(exception, "WebKey state of reservation {BookingId} could not be stored in time", stored.Booking.Id);
            return null;
        }
    }

    private async Task<StoredBooking> CurrentAsync(StoredBooking stored)
    {
        using var bound = new CancellationTokenSource(deadlines.ForFinalization);
        try {
            return await store.GetAsync(stored.Booking.Id, bound.Token) ?? stored;
        } catch (OperationCanceledException) {
            return stored;
        }
    }

    /// <summary>Ends at the cut-off whatever the callee does with its token. Only the exception type is logged: it can carry credentials or an access URL.</summary>
    private async Task<T?> RemoteAsync<T>(Func<CancellationToken, Task<T>> call)
    {
        var remaining = deadlines.UntilCutoff;
        if (remaining <= TimeSpan.Zero) {
            logger.LogWarning("WebKey work is out of time before the call to the provider ({FailureCategory})", "timeout");
            return default;
        }

        using var deadline = new CancellationTokenSource(remaining);
        string category;
        try {
            return await call(deadline.Token).WaitAsync(deadline.Token);
        } catch (Exception exception) when (exception is not FirestoreException) {
            category = exception is OperationCanceledException ? "timeout" : exception.GetType().Name;
        }

        logger.LogWarning("WebKey provider call could not be completed ({FailureCategory})", category);
        return default;
    }

    private bool ValidUrl(string? url) => url is not null && !url.Any(char.IsWhiteSpace) &&
        Uri.TryCreate(url, UriKind.Absolute, out var address) && address.IsWellFormedOriginalString() &&
        address.Scheme == Uri.UriSchemeHttps && address.UserInfo.Length == 0 && provider?.IsWebKeyUrl(address) == true;
}
