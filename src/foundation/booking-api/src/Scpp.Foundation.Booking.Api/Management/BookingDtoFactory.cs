using Scpp.Foundation.Booking.Api.AccessConflicts;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>Makes what a manager sees of stored reservations, with the warnings about access requests that conflict with them.</summary>
internal sealed class BookingDtoFactory(AccessConflictFinder conflicts)
{
    /// <summary>One reservation, with its warnings.</summary>
    internal async Task<BookingDto> CreateAsync(StoredBooking stored, CancellationToken cancellationToken) =>
        BookingMapper.ToDto(stored, await conflicts.CheckAsync([stored.Booking], cancellationToken));

    /// <summary>The reservations, in the order given, with their warnings; the access requests are read once for all of them.</summary>
    internal async Task<BookingDto[]> CreateAllAsync(IReadOnlyList<StoredBooking> stored, CancellationToken cancellationToken)
    {
        var check = await conflicts.CheckAsync([.. stored.Select(booking => booking.Booking)], cancellationToken);
        return [.. stored.Select(booking => BookingMapper.ToDto(booking, check))];
    }
}
