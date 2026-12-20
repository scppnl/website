using Scpp.Foundation.Booking.Api.Dayparts;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Storage;

internal static class BookingRecords
{
    internal static BookingRecord From(BookingRequestDto request, DateTimeOffset now)
    {
        // Seconds are plenty, and the stored and returned values then agree to the digit.
        var submittedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        return new BookingRecord
        {
            Id = request.SubmissionId!,
            Renter = new(request.Name!, request.Organisation ?? "", request.Email!, request.Phone ?? ""),
            Building = request.Building!,
            GroupType = request.GroupType!,
            Date = request.Date,
            Dayparts = [.. request.Dayparts!.OrderBy(DaypartCatalog.OrderOf)],
            Guests = request.Guests,
            Remarks = request.Remarks ?? "",
            SubmittedAt = submittedAt,
            History = [new BookingHistoryRecord(BookingHistoryEvent.Submitted, submittedAt)],
            ExpiresAt = BookingRetention.ExpiresAt(request.Date),
        };
    }

    internal static BookingRecord Added(BookingRequestDto request, string id, BookingStatus status, string by, DateTimeOffset now)
    {
        var addedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        return From(request, now) with
        {
            Id = id,
            Status = status,
            Source = BookingSource.Manager,
            History = [new BookingHistoryRecord(BookingHistoryEvent.Added, addedAt) { By = by, To = status }],
            TeamNotified = true,
        };
    }

    internal static BookingRecord Edited(BookingRecord booking, BookingEditDto edit) => booking with
    {
        Renter = new(edit.Name!, edit.Organisation ?? "", edit.Email!, edit.Phone ?? ""),
        Building = edit.Building!,
        GroupType = edit.GroupType!,
        Date = edit.Date,
        Dayparts = [.. edit.Dayparts!.OrderBy(DaypartCatalog.OrderOf)],
        Guests = edit.Guests,
        Remarks = edit.Remarks ?? "",
    };
}
