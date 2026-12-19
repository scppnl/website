using Scpp.Foundation.Booking.Api.AccessConflicts;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>Makes what a manager sees of a stored booking.</summary>
internal static class BookingMapper
{
    internal static BookingDto ToDto(StoredBooking stored, AccessConflictCheck check, BookingWebKeyDto? webKey = null)
    {
        var booking = stored.Booking;
        return new()
        {
            Id = booking.Id,
            Status = booking.Status,
            Source = booking.Source,
            Renter = new() { Name = booking.Renter.Name, Organisation = booking.Renter.Organisation, Email = booking.Renter.Email, Phone = booking.Renter.Phone },
            Building = booking.Building,
            GroupType = booking.GroupType,
            Date = booking.Date,
            Dayparts = booking.Dayparts,
            Guests = booking.Guests,
            Remarks = booking.Remarks,
            SubmittedAt = booking.SubmittedAt,
            StatusChange = StatusChange(booking),
            History = [.. booking.History.Select(Entry)],
            Revision = stored.UpdateTime,
            WebKey = webKey,
            AccessConflicts = check.For(booking.Id),
            AccessConflictsUnavailable = check.IsUnavailable(booking.Id),
        };
    }

    private static BookingStatusChangeDto? StatusChange(BookingRecord booking) =>
        BookingTransitions.LatestChange(booking) is { } change
            ? new() { By = change.By ?? "", At = change.At, Comment = change.Comment ?? "", Notified = change.Notified == true }
            : null;

    private static BookingHistoryEntryDto Entry(BookingHistoryRecord entry) => new()
    {
        Event = entry.Event, At = entry.At, By = entry.By, From = entry.From, To = entry.To, Comment = entry.Comment, Notified = entry.Notified,
    };
}
