using Scpp.Foundation.Booking.Api.AccessConflicts;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>Only the single-reservation GET includes a key URL.</summary>
internal sealed class BookingDtoFactory(AccessConflictFinder conflicts, WebKeyWorkflow webKeys, WebKeyDeadlines deadlines, ILogger<BookingDtoFactory> logger)
{
    internal async Task<BookingDto> CreateAsync(StoredBooking stored, CancellationToken cancellationToken) =>
        BookingMapper.ToDto(stored, await CheckAsync([stored.Booking], cancellationToken), Summary(stored.Booking));

    internal async Task<BookingDto> CreateDetailAsync(StoredBooking stored, CancellationToken cancellationToken)
    {
        var booking = stored.Booking;
        var check = await CheckAsync([booking], cancellationToken);
        var summary = Summary(booking);
        if (summary is null) {
            return BookingMapper.ToDto(stored, check);
        }

        var url = summary.Status == "ready" ? await webKeys.ReadyUrlAsync(booking, cancellationToken) : null;
        return BookingMapper.ToDto(stored, check, new()
        {
            Enabled = summary.Enabled,
            Status = summary.Status == "ready" && url is null ? "url-unavailable" : summary.Status,
            EmailStatus = summary.EmailStatus,
            Doors = WebKeyAccess.Doors(booking.Building),
            Periods = (booking.WebKey?.Periods ?? WebKeyAccess.Periods(booking)).Select(period =>
                new BookingWebKeyPeriodDto(period.Start, period.End)).ToArray(),
            Url = url,
        });
    }

    internal async Task<BookingDto[]> CreateAllAsync(IReadOnlyList<StoredBooking> stored, CancellationToken cancellationToken)
    {
        var check = await CheckAsync([.. stored.Select(booking => booking.Booking)], cancellationToken);
        return [.. stored.Select(booking => BookingMapper.ToDto(booking, check, Summary(booking.Booking)))];
    }

    private BookingWebKeyDto? Summary(BookingRecord booking)
    {
        if (booking.WebKey is { } key) {
            var (shown, emailStatus) = webKeys.Shown(booking);
            var expired = key.DesiredReference is not null && !webKeys.HasTimeLeft(booking) && !WebKeyWorkflow.NeedsRevocation(key);
            var status = expired ? "expired" : shown;
            return new() { Enabled = webKeys.Enabled, Status = status, EmailStatus = emailStatus };
        }

        if (!webKeys.Enabled) {
            // A completed reservation that would have had a key says so, so a manager knows to arrange access in Bold.
            return webKeys.NeedsKey(booking) ? new() { Enabled = false, Status = "disabled", EmailStatus = "none" } : null;
        }

        if (WebKeyAccess.Doors(booking.Building).Count == 0) {
            return new() { Enabled = true, Status = "not-needed", EmailStatus = "none" };
        }

        var statusWithoutKey = booking.Status == BookingStatus.Completed ? "missing" : "not-issued";
        return new() { Enabled = true, Status = webKeys.HasTimeLeft(booking) ? statusWithoutKey : "expired", EmailStatus = "none" };
    }

    /// <summary>
    /// The answer must still go out in time: a read that does not fit in what is left of the request leaves the reservations that
    /// could conflict as unavailable, which a manager sees as "not checked", never as "no conflicts".
    /// </summary>
    private async Task<AccessConflictCheck> CheckAsync(IReadOnlyList<BookingRecord> bookings, CancellationToken cancellationToken)
    {
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bound.CancelAfter(deadlines.ForFinalization);
        try {
            return await conflicts.CheckAsync(bookings, bound.Token);
        } catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested) {
            logger.LogWarning(exception, "Access conflicts could not be checked in time for {Count} reservations", bookings.Count);
            return new(new(), [.. bookings.Where(booking => BookingTransitions.Holds(booking.Status)).Select(booking => booking.Id)]);
        }
    }
}
