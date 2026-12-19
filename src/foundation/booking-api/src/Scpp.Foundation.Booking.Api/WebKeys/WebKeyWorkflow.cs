using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed class WebKeyWorkflow(
    IBookingStore store,
    IWebKeyProtection protection,
    IEnumerable<IBookingWebKeyProvider> providers,
    IRenterEmailSender mail,
    IConfiguration config,
    TimeProvider clock,
    ILogger<WebKeyWorkflow> logger)
{
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);
    private readonly IBookingWebKeyProvider? provider = providers.SingleOrDefault();

    internal bool Enabled => provider is not null && bool.TryParse(config["Booking:WebKeys:Enabled"], out var enabled) && enabled;

    internal bool IsClaimed(BookingRecord booking) => booking.WebKey?.ClaimUntil > clock.GetUtcNow();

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
                    RetryAfter = null,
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

    internal bool ShouldProcess(StoredBooking stored) =>
        provider is not null && stored.Booking.WebKey is { } key && !IsClaimed(stored.Booking) && key.RetryAfter.GetValueOrDefault() <= clock.GetUtcNow() &&
        (NeedsRevocation(key) ||
         Enabled && NeedsKey(stored.Booking) && key.DesiredReference is not null &&
         (key.Status is "pending" or "failed" || key.Status == "ready" && key.EmailStatus is "pending" or "sending"));

    internal async Task<StoredBooking> TryProcessAsync(StoredBooking stored)
    {
        if (!ShouldProcess(stored)) {
            return stored;
        }

        try {
            return await ProcessAsync(stored, CancellationToken.None);
        } catch (FirestoreException exception) {
            logger.LogWarning(exception, "WebKey processing for reservation {BookingId} could not be stored ({FailureCategory})",
                stored.Booking.Id, exception.Category);
            return stored;
        }
    }

    internal async Task<StoredBooking> ProcessAsync(StoredBooking stored, CancellationToken cancellationToken)
    {
        if (provider is null || stored.Booking.WebKey is not { } key || IsClaimed(stored.Booking)) {
            return stored;
        }

        if (NeedsRevocation(key)) {
            stored = await RevokeAsync(stored, key, cancellationToken);
            key = stored.Booking.WebKey!;
            if (NeedsRevocation(key)) {
                return stored;
            }
        }

        if (!Enabled || IsClaimed(stored.Booking) || key.DesiredReference is null || !NeedsKey(stored.Booking)) {
            return stored;
        }

        if (key.Status is "pending" or "failed") {
            stored = await IssueAsync(stored, key, cancellationToken);
            key = stored.Booking.WebKey!;
        }

        return !IsClaimed(stored.Booking) && key.Status == "ready" && key.EmailStatus is ("pending" or "sending")
            ? await SendAsync(stored, key, cancellationToken)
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

    private async Task<StoredBooking> RevokeAsync(StoredBooking stored, WebKeyRecord key, CancellationToken cancellationToken)
    {
        var claimed = await SaveAsync(stored, key with { Status = "revoking", ClaimUntil = clock.GetUtcNow() + Lease }, cancellationToken);
        if (claimed is null) {
            return await CurrentAsync(stored, cancellationToken);
        }

        using var deadline = Deadline(cancellationToken);
        var revoked = false;
        try {
            revoked = await provider!.RevokeAsync(key.ProviderReference!, deadline.Token);
        } catch (Exception exception) when (RemoteFailure(exception, cancellationToken)) {
            // Provider failures can carry credentials or access URLs. Report a category only.
        }

        if (!revoked) {
            return await FailureAsync(claimed, "revocation-failed", cancellationToken);
        }

        return await SaveAsync(claimed, key with
        {
            ProviderReference = null, EncryptedUrl = null, ClaimUntil = null, RetryAfter = null,
            Status = key.DesiredReference is null ? "revoked" : "pending",
        }, cancellationToken) ?? await CurrentAsync(claimed, cancellationToken);
    }

    private async Task<StoredBooking> IssueAsync(StoredBooking stored, WebKeyRecord key, CancellationToken cancellationToken)
    {
        var reference = key.DesiredReference!;
        var claimed = await SaveAsync(stored, key with
        {
            ProviderReference = reference, ClaimUntil = clock.GetUtcNow() + Lease,
        }, cancellationToken);
        if (claimed is null) {
            return await CurrentAsync(stored, cancellationToken);
        }

        using var deadline = Deadline(cancellationToken);
        try {
            var periods = key.Periods ?? [];
            if (!periods.Any(period => period.End > clock.GetUtcNow())) {
                return await FailureAsync(claimed, "expired", cancellationToken);
            }

            var result = await provider!.IssueAsync(new(reference, WebKeyAccess.Doors(claimed.Booking.Building), periods), deadline.Token);
            if (result.RequiresReview) {
                return await FailureAsync(claimed, "review", cancellationToken);
            }

            if (ValidUrl(result.Url) && await protection.EncryptAsync(reference, result.Url!, deadline.Token) is { } cipher) {
                return await SaveAsync(claimed, key with
                {
                    ProviderReference = reference, EncryptedUrl = cipher, Status = "ready", ClaimUntil = null, RetryAfter = null,
                }, cancellationToken) ?? await CurrentAsync(claimed, cancellationToken);
            }
        } catch (Exception exception) when (RemoteFailure(exception, cancellationToken)) {
            // An uncertain write is retried only through the provider's reconciliation contract.
        }

        return await FailureAsync(claimed, "failed", cancellationToken);
    }

    private async Task<StoredBooking> SendAsync(StoredBooking stored, WebKeyRecord key, CancellationToken cancellationToken)
    {
        // A crash after Gmail accepted the message leaves a durable sending state. Require manager review on recovery.
        if (key.EmailStatus == "sending") {
            return await SaveAsync(stored, key with { EmailStatus = "review", ClaimUntil = null }, cancellationToken)
                ?? await CurrentAsync(stored, cancellationToken);
        }

        var claimed = await SaveAsync(stored, key with
        {
            EmailStatus = "sending", ClaimUntil = clock.GetUtcNow() + Lease,
        }, cancellationToken);
        if (claimed is null) {
            return await CurrentAsync(stored, cancellationToken);
        }

        var outcome = await DeliverAsync(claimed.Booking, key, cancellationToken);
        return await RecordDeliveryAsync(claimed, key, outcome, cancellationToken);
    }

    private async Task<string> DeliverAsync(BookingRecord booking, WebKeyRecord key, CancellationToken cancellationToken)
    {
        using var deadline = Deadline(cancellationToken);
        try {
            if (await ReadyUrlAsync(booking, deadline.Token) is not { } url) {
                return "pending";
            }

            var latest = booking.History.LastOrDefault();
            var comment = latest?.To == BookingStatus.Completed ? latest.Comment ?? "" : "";
            var accepted = await mail.SendAsync(new(booking, BookingHistoryEvent.StatusChanged, comment)
            {
                WebKeyUrl = url,
                WebKeyPeriods = key.Periods ?? WebKeyAccess.Periods(booking),
            }, deadline.Token);
            return accepted ? "sent" : "review";
        } catch (Exception exception) when (RemoteFailure(exception, cancellationToken)) {
            return "review";
        }
    }

    private async Task<StoredBooking> RecordDeliveryAsync(
        StoredBooking claimed, WebKeyRecord key, string outcome, CancellationToken cancellationToken)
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
            WebKey = key with
            {
                EmailStatus = outcome, ClaimUntil = null, RetryAfter = outcome == "pending" ? clock.GetUtcNow() + RetryDelay : null,
            },
        };
        return await store.CommitAsync(new(claimed, updated, []), cancellationToken) ?? await CurrentAsync(claimed, cancellationToken);
    }

    private async Task<StoredBooking> FailureAsync(StoredBooking stored, string status, CancellationToken cancellationToken)
    {
        logger.LogWarning("WebKey processing for reservation {BookingId} is {KeyStatus}", stored.Booking.Id, status);
        return await SaveAsync(stored, stored.Booking.WebKey! with
        {
            Status = status, ClaimUntil = null, RetryAfter = clock.GetUtcNow() + RetryDelay,
        }, cancellationToken) ?? await CurrentAsync(stored, cancellationToken);
    }

    internal Task<StoredBooking?> SaveAsync(StoredBooking stored, WebKeyRecord key, CancellationToken cancellationToken) =>
        store.CommitAsync(new(stored, stored.Booking with { WebKey = key }, []), cancellationToken);

    private async Task<StoredBooking> CurrentAsync(StoredBooking stored, CancellationToken cancellationToken) =>
        await store.GetAsync(stored.Booking.Id, cancellationToken) ?? stored;

    private bool ValidUrl(string? url) => url is not null && !url.Any(char.IsWhiteSpace) &&
        Uri.TryCreate(url, UriKind.Absolute, out var address) && address.IsWellFormedOriginalString() &&
        address.Scheme == Uri.UriSchemeHttps && address.UserInfo.Length == 0 && provider?.IsWebKeyUrl(address) == true;

    private static bool RemoteFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException ||
        exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;

    private static CancellationTokenSource Deadline(CancellationToken cancellationToken)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(35));
        return deadline;
    }
}
