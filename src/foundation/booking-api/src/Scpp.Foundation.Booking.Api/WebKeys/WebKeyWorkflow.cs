using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>
/// Issues, revokes and mails reservation WebKeys, once, inside the booking call that needs it. Nothing is retried later: any failure,
/// running out of time included, leaves the key <c>failed</c> (or <c>revocation-failed</c>, or the mail <c>review</c>) for a manager.
/// The work stops at <see cref="WebKeyBudgets.WebKeyCutoff"/> after the call started, and the outcome is always saved.
/// </summary>
internal sealed class WebKeyWorkflow(
    IBookingStore store,
    IWebKeyProtection protection,
    IEnumerable<IBookingWebKeyProvider> providers,
    IRenterEmailSender mail,
    IConfiguration config,
    TimeProvider clock,
    WebKeyDeadlines deadlines,
    ILogger<WebKeyWorkflow> logger)
{
    /// <summary>How long a claim holds a reservation. A request that dies leaves the claim to expire; the key then shows as failed.</summary>
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    private readonly IBookingWebKeyProvider? provider = providers.SingleOrDefault();

    internal bool Enabled => provider is not null && bool.TryParse(config["Booking:WebKeys:Enabled"], out var enabled) && enabled;

    internal bool IsClaimed(BookingRecord booking) => booking.WebKey?.ClaimUntil > clock.GetUtcNow();

    /// <summary>
    /// What a manager sees of a key nobody holds a claim on. All work happens inside a request that holds the claim, so a key that
    /// is still issuing, revoking or sending without one belongs to a request that died: issuing is shown as <c>failed</c>,
    /// revoking as <c>revocation-failed</c> and a mail that may have gone out as <c>review</c>, so the buttons for those states
    /// appear. Any other key is shown as stored.
    /// </summary>
    internal (string Status, string EmailStatus) Shown(BookingRecord booking)
    {
        var key = booking.WebKey!;
        if (IsClaimed(booking)) {
            return (key.Status, key.EmailStatus);
        }

        var status = key.Status switch { "pending" => "failed", "revoking" => "revocation-failed", _ => key.Status };
        return (status, key.EmailStatus == "sending" ? "review" : key.EmailStatus);
    }

    internal bool NeedsKey(BookingRecord booking) => booking.Status == BookingStatus.Completed &&
        WebKeyAccess.Doors(booking.Building).Count > 0 && HasTimeLeft(booking);

    internal BookingRecord PrepareChange(BookingRecord before, BookingRecord after)
    {
        if (Enabled && NeedsKey(after) && (before.Status != BookingStatus.Completed || before.WebKey?.DesiredReference is not null && WebKeyAccess.Changed(before, after))) {
            return Schedule(after);
        }

        if (after.WebKey is { DesiredReference: not null } key && !NeedsKey(after)) {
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
            DesiredReference = $"scpp-booking:{booking.Id}:{Guid.NewGuid():N}",
            ProviderReference = booking.WebKey?.ProviderReference,
            Periods = WebKeyAccess.Periods(booking).Where(period => period.End > clock.GetUtcNow()).ToArray(),
        },
    };

    /// <summary>
    /// Does the work a change has just scheduled: a key to issue (status <c>pending</c>) or to revoke (<c>revoking</c>). A key that
    /// already failed is left to a manager, so an edit of something else does not try it again.
    /// </summary>
    internal async Task<StoredBooking> TryProcessAsync(StoredBooking stored)
    {
        if (stored.Booking.WebKey is not { Status: "pending" or "revoking" } || IsClaimed(stored.Booking)) {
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

    /// <summary>Revokes what is no longer wanted, issues the key that is, and mails it. Every outcome is saved, whatever the caller does.</summary>
    internal async Task<StoredBooking> ProcessAsync(StoredBooking stored)
    {
        if (provider is null || stored.Booking.WebKey is not { } key || IsClaimed(stored.Booking)) {
            return stored;
        }

        if (NeedsRevocation(key)) {
            stored = await RevokeAsync(stored, key);
            key = stored.Booking.WebKey!;
            if (NeedsRevocation(key)) {
                return stored;
            }
        }

        if (!Enabled || IsClaimed(stored.Booking) || key.DesiredReference is null || !NeedsKey(stored.Booking)) {
            return stored;
        }

        if (key.Status is "pending" or "failed") {
            stored = await IssueAsync(stored, key);
            key = stored.Booking.WebKey!;
        }

        return !IsClaimed(stored.Booking) && key.Status == "ready" && key.EmailStatus is ("pending" or "sending")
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

    private static bool NeedsRevocation(WebKeyRecord key) =>
        key.ProviderReference is not null && key.ProviderReference != key.DesiredReference;

    private async Task<StoredBooking> RevokeAsync(StoredBooking stored, WebKeyRecord key)
    {
        var claimed = await SaveAsync(stored, key with { Status = "revoking", ClaimUntil = clock.GetUtcNow() + Lease }, CancellationToken.None);
        if (claimed is null) {
            return await CurrentAsync(stored);
        }

        if (!await RemoteAsync(token => provider!.RevokeAsync(key.ProviderReference!, token))) {
            return await FailureAsync(claimed, "revocation-failed");
        }

        return await SaveAsync(claimed, key with
        {
            ProviderReference = null, EncryptedUrl = null, ClaimUntil = null,
            Status = key.DesiredReference is null ? "revoked" : "pending",
        }, CancellationToken.None) ?? await CurrentAsync(claimed);
    }

    private async Task<StoredBooking> IssueAsync(StoredBooking stored, WebKeyRecord key)
    {
        var reference = key.DesiredReference!;
        var claimed = await SaveAsync(stored, key with
        {
            ProviderReference = reference, ClaimUntil = clock.GetUtcNow() + Lease,
        }, CancellationToken.None);
        if (claimed is null) {
            return await CurrentAsync(stored);
        }

        var periods = key.Periods ?? [];
        if (!periods.Any(period => period.End > clock.GetUtcNow())) {
            return await FailureAsync(claimed, "expired");
        }

        var request = new WebKeyRequest(reference, WebKeyAccess.Doors(claimed.Booking.Building), periods);
        var result = await RemoteAsync(token => provider!.IssueAsync(request, token));
        if (ValidUrl(result?.Url) &&
            await RemoteAsync(token => protection.EncryptAsync(reference, result!.Url!, token)) is { } cipher) {
            return await SaveAsync(claimed, key with
            {
                ProviderReference = reference, EncryptedUrl = cipher, Status = "ready", ClaimUntil = null,
            }, CancellationToken.None) ?? await CurrentAsync(claimed);
        }

        return await FailureAsync(claimed, "failed");
    }

    private async Task<StoredBooking> SendAsync(StoredBooking stored, WebKeyRecord key)
    {
        // A request that died after Gmail accepted the message leaves a sending state. Require manager review.
        if (key.EmailStatus == "sending") {
            return await SaveAsync(stored, key with { EmailStatus = "review", ClaimUntil = null }, CancellationToken.None)
                ?? await CurrentAsync(stored);
        }

        // Too little time to mail within the call: the mail stays pending, and the page offers to send it.
        if (deadlines.UntilRequestEnd < deadlines.MailMinimum) {
            logger.LogWarning("WebKey mail for reservation {BookingId} is left pending: too little time is left in the request", stored.Booking.Id);
            return stored;
        }

        var claimed = await SaveAsync(stored, key with
        {
            EmailStatus = "sending", ClaimUntil = clock.GetUtcNow() + Lease,
        }, CancellationToken.None);
        if (claimed is null) {
            return await CurrentAsync(stored);
        }

        var outcome = await DeliverAsync(claimed.Booking, key);
        return await RecordDeliveryAsync(claimed, key, outcome);
    }

    private async Task<string> DeliverAsync(BookingRecord booking, WebKeyRecord key)
    {
        using var deadline = new CancellationTokenSource(deadlines.UntilRequestEnd);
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
        return await store.CommitAsync(new(claimed, updated, []), CancellationToken.None) ?? await CurrentAsync(claimed);
    }

    private async Task<StoredBooking> FailureAsync(StoredBooking stored, string status)
    {
        logger.LogWarning("WebKey processing for reservation {BookingId} is {KeyStatus}", stored.Booking.Id, status);
        return await SaveAsync(stored, stored.Booking.WebKey! with { Status = status, ClaimUntil = null }, CancellationToken.None)
            ?? await CurrentAsync(stored);
    }

    internal Task<StoredBooking?> SaveAsync(StoredBooking stored, WebKeyRecord key, CancellationToken cancellationToken) =>
        store.CommitAsync(new(stored, stored.Booking with { WebKey = key }, []), cancellationToken);

    private async Task<StoredBooking> CurrentAsync(StoredBooking stored) =>
        await store.GetAsync(stored.Booking.Id, CancellationToken.None) ?? stored;

    /// <summary>
    /// A call to the provider or to key protection, which ends at the cut-off whatever the callee does with its token. Any failure,
    /// including running out of time, is the default value: the caller treats it as failed. The exception is not logged beyond its
    /// type, because a provider's exception can carry credentials or an access URL.
    /// </summary>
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
