using Scpp.Foundation.Booking.Api.AccessConflicts;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>Makes the management views. Only the single-reservation GET includes a key URL.</summary>
internal sealed class BookingDtoFactory(AccessConflictFinder conflicts, WebKeyWorkflow webKeys)
{
    internal async Task<BookingDto> CreateAsync(StoredBooking stored, CancellationToken cancellationToken) =>
        BookingMapper.ToDto(stored, await conflicts.CheckAsync([stored.Booking], cancellationToken), Summary(stored.Booking));

    internal async Task<BookingDto> CreateDetailAsync(StoredBooking stored, CancellationToken cancellationToken)
    {
        var booking = stored.Booking;
        var check = await conflicts.CheckAsync([booking], cancellationToken);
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
        var check = await conflicts.CheckAsync([.. stored.Select(booking => booking.Booking)], cancellationToken);
        return [.. stored.Select(booking => BookingMapper.ToDto(booking, check, Summary(booking.Booking)))];
    }

    private BookingWebKeyDto? Summary(BookingRecord booking)
    {
        if (booking.WebKey is { } key) {
            var (shown, emailStatus) = webKeys.Shown(booking);
            var status = key.DesiredReference is not null && !webKeys.HasTimeLeft(booking) ? "expired" : shown;
            return new() { Enabled = webKeys.Enabled, Status = status, EmailStatus = emailStatus };
        }

        if (!webKeys.Enabled) {
            return null;
        }

        if (WebKeyAccess.Doors(booking.Building).Count == 0) {
            return new() { Enabled = true, Status = "not-needed", EmailStatus = "none" };
        }

        var statusWithoutKey = booking.Status == BookingStatus.Completed ? "missing" : "not-issued";
        return new() { Enabled = true, Status = webKeys.HasTimeLeft(booking) ? statusWithoutKey : "expired", EmailStatus = "none" };
    }
}
